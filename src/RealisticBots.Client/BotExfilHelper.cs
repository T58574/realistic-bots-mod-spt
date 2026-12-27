using System;
using CommonAssets.Scripts.Game;
using EFT;
using EFT.Interactive;
using UnityEngine;
using UnityEngine.AI;

namespace RealisticBots.Client;

/// <summary>
/// Selects reachable open exfiltration points (or fallback map unspawn/far points)
/// and cleanly extracts dry/disengaged bots from the raid.
/// </summary>
public static class BotExfilHelper
{
    public static bool TryPickExfilPoint(
        BotOwner bot,
        Vector3 threatPos,
        Vector3? excludePoint,
        out Vector3 targetPos,
        out string exfilName)
    {
        targetPos = Vector3.zero;
        exfilName = string.Empty;

        if (bot == null || bot.IsDead)
        {
            return false;
        }

        try
        {
            var controller = ExfiltrationController.Instance;
            if (controller != null)
            {
                var isScav = bot.Profile?.Info?.Side == EPlayerSide.Savage;
                var bestScore = float.NegativeInfinity;
                var found = false;

                if (isScav && controller.ScavExfiltrationPoints != null)
                {
                    EvaluatePoints(bot, threatPos, excludePoint, controller.ScavExfiltrationPoints, ref bestScore, ref targetPos, ref exfilName, ref found);
                }

                if (!found && controller.ExfiltrationPoints != null)
                {
                    EvaluatePoints(bot, threatPos, excludePoint, controller.ExfiltrationPoints, ref bestScore, ref targetPos, ref exfilName, ref found);
                }

                if (found)
                {
                    return true;
                }
            }

            // Fallback: BotZone UnSpawnPoints (works on maps or modes where exfil arrays are empty/locked).
            var unspawnPoints = bot.BotsGroup?.BotZone?.UnSpawnPoints;
            if (unspawnPoints != null && unspawnPoints.Length > 0)
            {
                var bestDist = float.NegativeInfinity;
                for (var i = 0; i < unspawnPoints.Length; i++)
                {
                    var up = unspawnPoints[i];
                    if (up == null)
                    {
                        continue;
                    }

                    var pos = up.transform.position;
                    if (excludePoint.HasValue && (pos - excludePoint.Value).sqrMagnitude < 25f)
                    {
                        continue;
                    }

                    var distFromBotSq = (pos - bot.Position).sqrMagnitude;
                    if (distFromBotSq < 35f * 35f)
                    {
                        continue;
                    }

                    var distFromThreat = (pos - threatPos).magnitude;
                    if (distFromThreat > bestDist && NavMesh.SamplePosition(pos, out var hit, 6f, NavMesh.AllAreas))
                    {
                        bestDist = distFromThreat;
                        targetPos = hit.position;
                        exfilName = "UnSpawnPoint";
                    }
                }

                if (!string.IsNullOrEmpty(exfilName))
                {
                    return true;
                }
            }
        }
        catch (Exception ex)
        {
            if (RealisticBotsClientPlugin.DebugLogging.Value)
            {
                RealisticBotsClientPlugin.Log.LogWarning($"TryPickExfilPoint failed: {ex.Message}");
            }
        }

        return false;
    }

    private static void EvaluatePoints(
        BotOwner bot,
        Vector3 threatPos,
        Vector3? excludePoint,
        ExfiltrationPoint[] points,
        ref float bestScore,
        ref Vector3 bestPos,
        ref string bestName,
        ref bool found)
    {
        var botPos = bot.Position;
        var toThreat = threatPos - botPos;
        toThreat.y = 0f;
        var hasThreatDir = toThreat.sqrMagnitude > 4f;
        if (hasThreatDir)
        {
            toThreat.Normalize();
        }

        for (var i = 0; i < points.Length; i++)
        {
            var ep = points[i];
            if (ep == null || !ep.gameObject.activeInHierarchy)
            {
                continue;
            }

            if (ep.Status is EExfiltrationStatus.NotPresent or EExfiltrationStatus.Hidden or EExfiltrationStatus.UncompleteRequirements)
            {
                continue;
            }

            // Skip paid/key/coop extracts so bots don't get stuck at locked gates.
            if (ep.HasRequirements && ep.Status != EExfiltrationStatus.RegularMode && ep.Status != EExfiltrationStatus.Countdown)
            {
                continue;
            }

            var rawPos = ep.ExtendedCollider != null ? ep.ExtendedCollider.bounds.center : ep.transform.position;
            if (excludePoint.HasValue && (rawPos - excludePoint.Value).sqrMagnitude < 36f)
            {
                continue;
            }

            if (!NavMesh.SamplePosition(rawPos, out var hit, 8f, NavMesh.AllAreas))
            {
                continue;
            }

            var toExfil = hit.position - botPos;
            var dist = toExfil.magnitude;
            if (dist < 4f)
            {
                continue;
            }

            // Prefer reachable extracts that don't force running straight through the threat.
            var score = -dist;
            var threatDistToExfil = (hit.position - threatPos).magnitude;
            if (threatDistToExfil < 15f)
            {
                score -= 120f;
            }

            if (hasThreatDir)
            {
                var exfilDir = toExfil;
                exfilDir.y = 0f;
                if (exfilDir.sqrMagnitude > 1f)
                {
                    exfilDir.Normalize();
                    var dot = Vector3.Dot(exfilDir, toThreat);
                    // Penalize running directly toward threat, reward running away.
                    score -= dot * 60f;
                }
            }

            if (score > bestScore)
            {
                bestScore = score;
                bestPos = hit.position;
                bestName = ep.Settings?.Name ?? ep.name;
                found = true;
            }
        }
    }

    /// <summary>
    /// Safely settles a dry or critically crippled bot into low-profile hold at the extract
    /// instead of calling BotLeaveData.RemoveFromMap(). In SPT 5.0 LocalGame, RemoveFromMap()
    /// destroys the Player GameObject asynchronously while leaving dangling references in
    /// BaseLocalGame._players and AITaskManager's LookSensor loop (causing continuous NRE spam
    /// and raid-end CleanUp exceptions).
    /// </summary>
    public static bool TryCompleteExtraction(BotOwner bot, string exfilName)
    {
        if (bot == null || bot.IsDead)
        {
            return false;
        }

        try
        {
            bot.Mover?.Sprint(false, false);
            bot.Mover?.Stop();
            bot.Mover?.SetPose(0f);

            if (BotFleeController.IsDryDisengaged(bot))
            {
                try
                {
                    bot.WeaponManager?.Selector?.ChangeToMelee();
                }
                catch
                {
                    // Ignore if melee switch is unavailable.
                }
            }

            if (RealisticBotsClientPlugin.DebugLogging.Value)
            {
                var role = bot.Profile?.Info?.Settings?.Role.ToString() ?? "?";
                RealisticBotsClientPlugin.Log.LogInfo(
                    $"Bot '{role}' reached extract '{exfilName}' and is holding safely out of combat.");
            }

            return true;
        }
        catch (Exception ex)
        {
            RealisticBotsClientPlugin.Log.LogWarning($"Bot extract hold setup failed: {ex.Message}");
        }

        return false;
    }
}
