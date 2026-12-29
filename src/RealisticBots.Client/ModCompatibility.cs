using System;
using System.Collections.Generic;
using System.Reflection;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;

namespace RealisticBots.Client;

/// <summary>
/// Zero-dependency runtime mod compatibility detector for Fika (co-op), ORBIT,
/// Questing Bots, and SAIN. Inspects BepInEx's IL2CPPChainloader.Instance.Plugins
/// once at startup and refreshes on GameWorld.OnGameStarted so plugin load order
/// never matters. Users can override auto-compatibility anytime via F12 (AutoModCompatibility).
/// </summary>
public static class ModCompatibility
{
    public static bool IsFikaInstalled { get; private set; }
    public static bool IsOrbitInstalled { get; private set; }
    public static bool IsQuestingBotsInstalled { get; private set; }
    public static bool IsSainInstalled { get; private set; }
    public static bool IsExternalAiLimiterInstalled { get; private set; }

    private static bool _scannedAfterLoad;
    private static string _lastLoggedSummary;

    // Cached reflection handles for Fika.Core.Main.Utils.FikaBackendUtils (optional, no compile-time ref)
    private static bool _fikaReflectionResolved;
    private static PropertyInfo _fikaIsClientProp;
    private static PropertyInfo _fikaIsServerProp;
    private static PropertyInfo _fikaIsHeadlessProp;
    private static PropertyInfo _fikaClientTypeProp;

    private static bool _cachedIsRemoteClient;
    private static float _nextFikaRoleCheckTime;

    public static void RefreshDetection(bool isRaidStart = false)
    {
        try
        {
            var plugins = IL2CPPChainloader.Instance?.Plugins;
            if (plugins != null && plugins.Count > 0)
            {
                var foundFika = false;
                var foundOrbit = false;
                var foundQuesting = false;
                var foundSain = false;
                var foundExternalLimiter = false;

                foreach (var kv in plugins)
                {
                    var guid = kv.Key ?? string.Empty;
                    var name = kv.Value?.Metadata?.Name ?? string.Empty;

                    if (guid.Equals("com.fika.core", StringComparison.OrdinalIgnoreCase)
                        || guid.IndexOf("fika.core", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        foundFika = true;
                    }

                    if (guid.Equals("com.chazut.orbit", StringComparison.OrdinalIgnoreCase)
                        || guid.EndsWith(".orbit", StringComparison.OrdinalIgnoreCase)
                        || name.Equals("ORBIT", StringComparison.OrdinalIgnoreCase))
                    {
                        foundOrbit = true;
                    }

                    if (guid.IndexOf("questingbots", StringComparison.OrdinalIgnoreCase) >= 0
                        || name.IndexOf("Questing Bots", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        foundQuesting = true;
                    }

                    if (guid.Equals("me.sol.sain", StringComparison.OrdinalIgnoreCase)
                        || guid.IndexOf(".sain", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        foundSain = true;
                    }

                    if (guid.IndexOf("ailimit", StringComparison.OrdinalIgnoreCase) >= 0
                        || name.IndexOf("AI Limit", StringComparison.OrdinalIgnoreCase) >= 0
                        || name.IndexOf("AILimit", StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        foundExternalLimiter = true;
                    }
                }

                IsFikaInstalled = foundFika;
                IsOrbitInstalled = foundOrbit;
                IsQuestingBotsInstalled = foundQuesting;
                IsSainInstalled = foundSain;
                IsExternalAiLimiterInstalled = foundExternalLimiter;
                _scannedAfterLoad = true;
            }
        }
        catch
        {
            // Keep startup resilient if Chainloader is unavailable.
        }

        if (IsFikaInstalled && !_fikaReflectionResolved)
        {
            ResolveFikaReflection();
        }

        if (isRaidStart)
        {
            _nextFikaRoleCheckTime = 0f;
            _cachedIsRemoteClient = EvaluateFikaRemoteClient();
            LogCompatibilitySummaryOnce();
        }
    }

    /// <summary>
    /// True when running as a connected Fika co-op client (non-host).
    /// On Fika remote clients, bots are simulated on the host/headless server, so local bot AI hooks should no-op.
    /// </summary>
    public static bool IsFikaRemoteClient()
    {
        if (!IsFikaInstalled)
        {
            return false;
        }

        var now = UnityEngine.Time.time;
        if (now < _nextFikaRoleCheckTime)
        {
            return _cachedIsRemoteClient;
        }

        _nextFikaRoleCheckTime = now + 2.0f;
        _cachedIsRemoteClient = EvaluateFikaRemoteClient();
        return _cachedIsRemoteClient;
    }

    private static bool AutoCompat =>
        RealisticBotsClientPlugin.AutoModCompatibility != null
        && RealisticBotsClientPlugin.AutoModCompatibility.Value;

    /// <summary>
    /// Master gate for bot AI hooks: disabled automatically on connected non-host Fika clients.
    /// </summary>
    public static bool ShouldRunBotAi =>
        RealisticBotsClientPlugin.EnablePlugin != null
        && RealisticBotsClientPlugin.EnablePlugin.Value
        && (!AutoCompat || !IsFikaRemoteClient());

    public static bool AllowAiLimiter =>
        ShouldRunBotAi
        && RealisticBotsClientPlugin.EnableAiLimiter != null
        && RealisticBotsClientPlugin.EnableAiLimiter.Value
        && (!AutoCompat || (!IsFikaInstalled && !IsExternalAiLimiterInstalled));

    public static bool AllowTacticalRoam =>
        ShouldRunBotAi
        && RealisticBotsClientPlugin.EnableTacticalRoam.Value
        && (!AutoCompat || (!IsOrbitInstalled && !IsQuestingBotsInstalled && !IsSainInstalled));

    public static bool AllowFairHearing =>
        ShouldRunBotAi
        && RealisticBotsClientPlugin.EnableFairHearing.Value
        && (!AutoCompat || !IsSainInstalled);

    public static bool AllowVoiceChatterAndBanter =>
        ShouldRunBotAi
        && RealisticBotsClientPlugin.EnableExpandedVoices.Value
        && RealisticBotsClientPlugin.EnableCombatChatterAndBanter.Value
        && (!AutoCompat || !IsSainInstalled);

    public static bool AllowTurnSpeedLimit =>
        ShouldRunBotAi
        && RealisticBotsClientPlugin.EnableTurnSpeedLimit.Value
        && (!AutoCompat || !IsSainInstalled);

    public static bool AllowSbeuCombat =>
        ShouldRunBotAi
        && (!AutoCompat || !IsSainInstalled);

    public static bool AllowCombatGearUpgrade =>
        ShouldRunBotAi
        && RealisticBotsClientPlugin.EnableCombatGearUpgrade.Value
        && (!AutoCompat || (!IsOrbitInstalled && !IsFikaInstalled));

    public static bool AllowExtractWhenDry =>
        ShouldRunBotAi
        && RealisticBotsClientPlugin.EnableExtractWhenDry.Value
        && (!AutoCompat || !IsOrbitInstalled);

    /// <summary>
    /// Local bot corpse/ground inventory mutations (weapon/ammo/med pickups) are auto-disabled on Fika hosts
    /// when AutoModCompatibility is enabled so corpses never desync/blink for remote co-op teammates.
    /// </summary>
    public static bool AllowCorpseWeaponScavenge =>
        ShouldRunBotAi
        && RealisticBotsClientPlugin.EnableSeekWeaponWhenDry.Value
        && (!AutoCompat || !IsFikaInstalled);

    public static bool AllowCorpseMedScavenge =>
        ShouldRunBotAi
        && RealisticBotsClientPlugin.EnableCrippledSurvival.Value
        && (!AutoCompat || !IsFikaInstalled);

    public static bool AllowTacticalMagRepack =>
        ShouldRunBotAi
        && RealisticBotsClientPlugin.EnableTacticalMagRepack.Value
        && (!AutoCompat || !IsFikaInstalled);

    /// <summary>
    /// True only when at least one corpse/ground loot scavenging feature is enabled.
    /// Avoids indexing GameWorld.LootItems on Fika hosts where corpse mutations are paused.
    /// </summary>
    public static bool NeedsLootIndex =>
        AllowCorpseWeaponScavenge || AllowCorpseMedScavenge || AllowCombatGearUpgrade;

    /// <summary>
    /// In Fika co-op on the host, allow vulnerability pushes to react to any alive human player (!player.IsAI),
    /// not just the local host player.
    /// </summary>
    public static bool ShouldReactToAllHumanPlayers =>
        IsFikaInstalled && AutoCompat && !IsFikaRemoteClient();

    private static void ResolveFikaReflection()
    {
        _fikaReflectionResolved = true;
        try
        {
            var backendType = AccessTools.TypeByName("Fika.Core.Main.Utils.FikaBackendUtils");
            if (backendType == null)
            {
                return;
            }

            const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static;
            _fikaIsClientProp = backendType.GetProperty("IsClient", flags);
            _fikaIsServerProp = backendType.GetProperty("IsServer", flags);
            _fikaIsHeadlessProp = backendType.GetProperty("IsHeadless", flags);
            _fikaClientTypeProp = backendType.GetProperty("ClientType", flags);
        }
        catch
        {
            // Fall back safely to host mode if Fika internals change.
        }
    }

    private static bool EvaluateFikaRemoteClient()
    {
        if (!IsFikaInstalled)
        {
            return false;
        }

        if (!_fikaReflectionResolved)
        {
            ResolveFikaReflection();
        }

        try
        {
            if (_fikaIsHeadlessProp != null && _fikaIsHeadlessProp.GetValue(null) is bool headless && headless)
            {
                return false;
            }

            if (_fikaIsServerProp != null && _fikaIsServerProp.GetValue(null) is bool isServer)
            {
                if (isServer)
                {
                    return false;
                }
            }

            if (_fikaIsClientProp != null && _fikaIsClientProp.GetValue(null) is bool isClient)
            {
                return isClient;
            }

            if (_fikaClientTypeProp != null)
            {
                var val = _fikaClientTypeProp.GetValue(null);
                if (val != null)
                {
                    var name = val.ToString();
                    return string.Equals(name, "Client", StringComparison.OrdinalIgnoreCase);
                }
            }
        }
        catch
        {
            // Keep raid safe if Fika property signature differs.
        }

        return false;
    }

    private static void LogCompatibilitySummaryOnce()
    {
        if (!_scannedAfterLoad)
        {
            return;
        }

        var detected = new List<string>(4);
        if (IsFikaInstalled)
        {
            detected.Add(_cachedIsRemoteClient ? "Fika (Remote Client -> AI hooks paused)" : "Fika (Host -> corpse looting/repack paused for co-op sync, multi-player push active)");
        }

        if (IsOrbitInstalled)
        {
            detected.Add("ORBIT (TacticalRoam, CombatGearUpgrade, ExtractWhenDry deferred to ORBIT)");
        }

        if (IsQuestingBotsInstalled)
        {
            detected.Add("QuestingBots (TacticalRoam deferred)");
        }

        if (IsSainInstalled)
        {
            detected.Add("SAIN (TacticalRoam, FairHearing, VoiceChatter/Banter & TurnLimit deferred)");
        }

        if (IsExternalAiLimiterInstalled)
        {
            detected.Add("External AI Limiter (built-in AiLimiter deferred)");
        }

        if (detected.Count == 0)
        {
            return;
        }

        var mode = AutoCompat ? "AutoModCompatibility=ON" : "AutoModCompatibility=OFF (manual config)";
        var summary = $"[Compat] {mode}: {string.Join(" | ", detected)}";
        if (string.Equals(_lastLoggedSummary, summary, StringComparison.Ordinal))
        {
            return;
        }

        _lastLoggedSummary = summary;
        RealisticBotsClientPlugin.Log?.LogInfo(summary);
    }
}
