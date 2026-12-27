#!/usr/bin/env node
/**
 * Standalone Forge Version Publisher for Realistic Bots (SPT 5.0.x).
 *
 * Forge's /api/v0 REST API is read-only (no write endpoints for versions), so
 * this script fetches the latest GitHub Release metadata (zip URL, SHA-256,
 * VirusTotal link, release notes), checks whether that version is already
 * published on Forge, and fills the authenticated Livewire form at
 * https://sp-mod.com/mod/<id>/version/create inside a persistent local browser
 * profile (using system Edge or Chrome — no bundled browser download needed).
 */

import fs from "node:fs";
import os from "node:os";
import path from "node:path";
import readline from "node:readline/promises";
import { chromium } from "playwright-core";

const DEFAULT_REPO = "T58574/realistic-bots-mod-spt";
const DEFAULT_MOD_ID = process.env.FORGE_MOD_ID || "3754";
const DEFAULT_MOD_SLUG = process.env.FORGE_MOD_SLUG || "realistic-bots";
const DEFAULT_SPT_CONSTRAINT = "~5.0.0";
const DEFAULT_FIKA = "Compatibility Unknown";
const DEFAULT_DEPENDENCIES = [
  { modId: "902", search: "BigBrain", constraint: "~2.0.0" },
];

function parseArgs(argv) {
  const opts = {
    repo: DEFAULT_REPO,
    modId: DEFAULT_MOD_ID,
    modSlug: DEFAULT_MOD_SLUG,
    sptConstraint: DEFAULT_SPT_CONSTRAINT,
    fika: DEFAULT_FIKA,
    version: null,
    browser: "auto",
    profile: defaultProfileDir(),
    submit: false,
    dryRun: false,
    waitForRelease: false,
    keepOpen: false,
  };

  for (let i = 0; i < argv.length; i++) {
    const a = argv[i];
    const next = () => {
      const v = argv[++i];
      if (!v) throw new Error(`Missing value for flag ${a}`);
      return v;
    };
    if (a === "--version" || a === "-v") opts.version = next().replace(/^v/, "");
    else if (a === "--repo") opts.repo = next();
    else if (a === "--mod-id") opts.modId = next();
    else if (a === "--mod-slug") opts.modSlug = next();
    else if (a === "--spt") opts.sptConstraint = next();
    else if (a === "--fika") opts.fika = next();
    else if (a === "--browser") opts.browser = next();
    else if (a === "--profile") opts.profile = path.resolve(next());
    else if (a === "--submit") opts.submit = true;
    else if (a === "--dry-run") opts.dryRun = true;
    else if (a === "--wait") opts.waitForRelease = true;
    else if (a === "--keep-open") opts.keepOpen = true;
    else if (a === "--help" || a === "-h") {
      printHelp();
      process.exit(0);
    } else {
      throw new Error(`Unknown argument: ${a}. Use --help for usage.`);
    }
  }
  return opts;
}

function defaultProfileDir() {
  const base =
    process.platform === "win32" && process.env.LOCALAPPDATA
      ? process.env.LOCALAPPDATA
      : path.join(os.homedir(), ".local", "share");
  const shared = path.join(base, "stash-forge-publisher", "profile");
  if (fs.existsSync(shared)) {
    return shared;
  }
  return path.join(base, "realistic-bots-forge-publisher", "profile");
}

function printHelp() {
  console.log(`Usage: node publish.mjs --mod-id <FORGE_MOD_ID> [options]

Options:
  --mod-id <id>        Forge numeric mod ID (or set FORGE_MOD_ID env var)
  --mod-slug <slug>    Forge mod slug (default: ${DEFAULT_MOD_SLUG})
  --version <X.Y.Z>    Publish a specific GitHub release tag (default: latest)
  --spt <constraint>   SPT SemVer constraint (default: ${DEFAULT_SPT_CONSTRAINT})
  --fika <status>      Compatible | Incompatible | Compatibility Unknown (default: ${DEFAULT_FIKA})
  --submit             Submit automatically after verifying filled fields (no prompt)
  --dry-run            Fill form and verify values, then stop without submitting
  --wait               Wait up to 15 minutes for GitHub Release CI assets to appear
  --browser <name>     auto | msedge | chrome | chromium (default: auto)
  --profile <dir>      Persistent browser profile dir (default: OS app data)
  --repo <owner/name>  GitHub repository (default: ${DEFAULT_REPO})
  --keep-open          Keep browser open after finishing
`);
}

async function fetchJson(url, headers = {}) {
  const res = await fetch(url, {
    headers: {
      "User-Agent": "realistic-bots-forge-publisher/1.0",
      Accept: "application/json",
      ...headers,
    },
  });
  if (!res.ok) {
    const err = new Error(`HTTP ${res.status} for ${url}`);
    err.status = res.status;
    throw err;
  }
  return res.json();
}

async function fetchText(url) {
  const res = await fetch(url, {
    headers: { "User-Agent": "realistic-bots-forge-publisher/1.0" },
  });
  if (!res.ok) throw new Error(`HTTP ${res.status} for ${url}`);
  return res.text();
}

function parseSha256Sums(text, filename) {
  for (const line of text.split(/\r?\n/)) {
    const m = line.trim().match(/^([a-fA-F0-9]{64})\s+\*?(.+)$/);
    if (m && m[2].trim() === filename) {
      return m[1].toLowerCase();
    }
  }
  return null;
}

async function resolveReleaseData(opts) {
  const endpoint = opts.version
    ? `https://api.github.com/repos/${opts.repo}/releases/tags/v${opts.version}`
    : `https://api.github.com/repos/${opts.repo}/releases/latest`;

  const deadline = Date.now() + (opts.waitForRelease ? 15 * 60_000 : 0);
  let release = null;

  while (true) {
    try {
      const candidate = await fetchJson(endpoint);
      const assets = candidate.assets ?? [];
      const hasZip = assets.some((a) => a.name.toLowerCase().endsWith(".zip"));
      const hasSums = assets.some((a) => a.name === "SHA256SUMS.txt");
      const hasVtSection = String(candidate.body ?? "").includes("virustotal.com");
      if (hasZip && hasSums && (!opts.waitForRelease || hasVtSection)) {
        release = candidate;
        break;
      }
      if (Date.now() >= deadline) {
        if (hasZip && hasSums) {
          release = candidate;
          break;
        }
        throw new Error(
          `Release ${candidate.tag_name} is missing expected assets (need .zip and SHA256SUMS.txt).`
        );
      }
      console.log(`Waiting for CI assets & VirusTotal report on ${candidate.tag_name}...`);
    } catch (err) {
      if (Date.now() >= deadline) throw err;
      console.log(`Waiting for GitHub release (${err.message})...`);
    }
    await sleep(20_000);
  }

  const version = String(release.tag_name).replace(/^v/, "").trim();
  const assets = release.assets ?? [];
  const zipAsset = assets.find((a) => a.name.toLowerCase().endsWith(".zip"));
  const sumsAsset = assets.find((a) => a.name === "SHA256SUMS.txt");

  if (!zipAsset || !sumsAsset) {
    throw new Error(`Could not find .zip / SHA256SUMS.txt in ${release.tag_name}`);
  }

  const sumsText = await fetchText(sumsAsset.browser_download_url);
  const zipSha256 = parseSha256Sums(sumsText, zipAsset.name);
  if (!zipSha256) {
    throw new Error(`SHA256SUMS.txt does not contain a hash for ${zipAsset.name}`);
  }

  const rawBody = String(release.body ?? "").trim();
  const description = rawBody.replace(/^##\s*\[?v?[^\]]+\]?[^\n]*\r?\n+/, "").trim() || `Release v${version}`;

  return {
    version,
    tag: release.tag_name,
    releaseUrl: release.html_url,
    zipUrl: zipAsset.browser_download_url,
    zipName: zipAsset.name,
    zipSha256,
    vtUrl: `https://www.virustotal.com/gui/file/${zipSha256}`,
    description,
  };
}

async function getPublishedForgeVersions(modId) {
  try {
    const data = await fetchJson(`https://sp-mod.com/api/v0/mod/${modId}/versions`);
    return (data.data ?? []).map((v) => String(v.version));
  } catch (err) {
    // Brand-new or unpublished mods return 404 from /api/v0 until their first version goes live.
    if (err?.status === 404) {
      return [];
    }
    throw err;
  }
}

async function launchBrowser(opts) {
  fs.mkdirSync(opts.profile, { recursive: true });
  const candidates =
    opts.browser === "auto"
      ? process.platform === "win32"
        ? ["msedge", "chrome", "chromium"]
        : ["chrome", "chromium", "msedge"]
      : [opts.browser];

  let lastErr = null;
  for (const ch of candidates) {
    try {
      const launchOpts = {
        headless: false,
        viewport: { width: 1320, height: 900 },
      };
      if (ch !== "chromium") launchOpts.channel = ch;
      const ctx = await chromium.launchPersistentContext(opts.profile, launchOpts);
      console.log(`Launched browser: ${ch}`);
      return ctx;
    } catch (err) {
      lastErr = err;
    }
  }
  throw new Error(
    `Failed to launch any browser (${candidates.join(", ")}). ` +
      `Install Microsoft Edge or Google Chrome, or run "npx playwright-core install chromium". ` +
      `Last error: ${lastErr?.message ?? lastErr}`
  );
}

function isForgeAuthUrl(rawUrl) {
  try {
    const u = new URL(rawUrl);
    if (u.hostname !== "sp-mod.com") return true;
    const p = u.pathname.toLowerCase();
    return (
      p.startsWith("/login") ||
      p.startsWith("/register") ||
      p.startsWith("/forgot-password") ||
      p.startsWith("/reset-password") ||
      p.startsWith("/two-factor") ||
      p.startsWith("/email/verify") ||
      p.startsWith("/auth/") ||
      p.startsWith("/oauth") ||
      p.includes("/callback")
    );
  } catch {
    return true;
  }
}

async function isLoggedInOnPage(page) {
  const hasLoginBtn = await page
    .locator('nav a[href*="/login"], a[href="https://sp-mod.com/login"]')
    .count()
    .catch(() => 0);
  if (hasLoginBtn > 0) return false;

  const hasAuthMarkers = await page
    .locator(
      'input[name="version"], button[aria-label="Notifications"], a[href*="/version/create"], form[action*="/logout"]'
    )
    .count()
    .catch(() => 0);
  return hasAuthMarkers > 0;
}

async function ensureLoggedIn(page, createUrl) {
  await page.goto(createUrl, { waitUntil: "domcontentloaded" });
  await page.waitForTimeout(1500);

  if (!isForgeAuthUrl(page.url()) && (await isLoggedInOnPage(page))) {
    return;
  }

  console.log("\nNot logged in to Forge yet.");
  console.log("Please finish logging in inside the opened browser window (OAuth / 2FA supported).");
  console.log("Waiting up to 5 minutes...\n");

  const deadline = Date.now() + 5 * 60_000;
  let lastWaitLog = "";

  while (Date.now() < deadline) {
    if (page.isClosed()) {
      throw new Error("Browser window was closed before login completed.");
    }
    await sleep(1500);

    const curUrl = page.url();
    if (isForgeAuthUrl(curUrl)) {
      let host = curUrl;
      try {
        host = new URL(curUrl).hostname + new URL(curUrl).pathname;
      } catch {}
      if (host !== lastWaitLog) {
        lastWaitLog = host;
        console.log(`Waiting for login flow (${host})...`);
      }
      continue;
    }

    await page.waitForTimeout(1200);
    if (isForgeAuthUrl(page.url())) continue;

    const onCreateForm = (await page.locator('input[name="version"]').count().catch(() => 0)) > 0;
    if (onCreateForm) return;

    if (!(await isLoggedInOnPage(page))) {
      continue;
    }

    try {
      await page.goto(createUrl, { waitUntil: "domcontentloaded" });
      await page.waitForTimeout(1200);
      if ((await page.locator('input[name="version"]').count().catch(() => 0)) > 0) {
        return;
      }
    } catch (err) {
      const msg = String(err?.message ?? err);
      if (msg.includes("ERR_ABORTED") || msg.includes("interrupted by another navigation")) {
        continue;
      }
      throw err;
    }
  }
  throw new Error("Timed out waiting for Forge login.");
}

async function fillAndVerifyForm(page, rel, opts) {
  const versionInput = page.locator('input[name="version"]');
  await versionInput.waitFor({ state: "visible", timeout: 15_000 });

  await versionInput.fill(rel.version);
  await versionInput.blur();

  const descArea = page.locator('textarea[name="description"]');
  await descArea.waitFor({ state: "visible", timeout: 10_000 });
  await descArea.click();
  await descArea.fill(rel.description);
  await descArea.dispatchEvent("input");
  await descArea.dispatchEvent("change");
  await descArea.blur();

  const linkInput = page.locator('input[name="link"]');
  await linkInput.fill(rel.zipUrl);
  await linkInput.blur();

  const sptInput = page.locator('input[name="sptVersionConstraint"]');
  await sptInput.fill(opts.sptConstraint);
  await sptInput.dispatchEvent("input");
  await page.waitForTimeout(700);
  await sptInput.blur();

  const vtUrlInput = page.locator('input[name="virusTotalLinks.0.url"]');
  await vtUrlInput.fill(rel.vtUrl);
  await vtUrlInput.blur();

  const vtLabelInput = page.locator('input[name="virusTotalLinks.0.label"]');
  await vtLabelInput.fill(rel.zipName);
  await vtLabelInput.blur();

  const fikaBtn = page.locator('ui-select[wire\\:model="fikaCompatibilityStatus"] button').first();
  if ((await fikaBtn.count()) > 0) {
    await fikaBtn.click();
    await page.waitForTimeout(300);
    const opt = page
      .locator("ui-option, [role='option']")
      .filter({ hasText: new RegExp(`^\\s*${escapeRegex(opts.fika)}\\s*$`, "i") })
      .first();
    if ((await opt.count()) > 0) {
      await opt.click();
      await page.waitForTimeout(300);
    } else {
      console.warn(`Warning: could not find Fika option "${opts.fika}". Select it manually.`);
    }
  } else {
    console.warn("Warning: Fika compatibility dropdown not found; check it manually.");
  }

  // Attach required Forge mod dependencies (e.g. BigBrain ~1.5.0 for SPT 4.1.x).
  for (let i = 0; i < DEFAULT_DEPENDENCIES.length; i++) {
    const dep = DEFAULT_DEPENDENCIES[i];
    const addDepBtn = page.locator("main button", { hasText: /Add Dependency/i }).first();
    if ((await addDepBtn.count()) > 0) {
      await addDepBtn.click();
      await page.waitForTimeout(700);
      const searchInput = page.locator('main input[name="search"]').nth(i);
      await searchInput.fill(dep.search);
      await page.waitForTimeout(1200);
      const opt = page
        .locator(`main ui-option[value="${dep.modId}"]`)
        .first();
      if ((await opt.count()) > 0) {
        await searchInput.click();
        await page.waitForTimeout(250);
        await opt.click();
        await page.waitForTimeout(700);
      } else {
        console.warn(`Warning: could not auto-select dependency "${dep.search}" (#${dep.modId}).`);
      }
      const consInput = page.locator(`input[name="dependencies.${i}.constraint"]`);
      if ((await consInput.count()) > 0) {
        await consInput.fill(dep.constraint);
        await consInput.dispatchEvent("input");
        await consInput.blur();
        await page.waitForTimeout(600);
      }
    }
  }

  const nowBtn = page.locator("main button", { hasText: /^\s*Now\s*$/ }).first();
  if ((await nowBtn.count()) > 0) {
    await nowBtn.click();
    await page.waitForTimeout(500);
  } else {
    console.warn('Warning: "Now" publish date button not found; set Publish Date manually.');
  }

  await page.waitForTimeout(2500);

  const actual = {
    version: await versionInput.inputValue(),
    descriptionLen: (await descArea.inputValue()).trim().length,
    link: await linkInput.inputValue(),
    spt: await sptInput.inputValue(),
    vtUrl: await vtUrlInput.inputValue(),
    vtLabel: await vtLabelInput.inputValue(),
    fikaText: (await fikaBtn.count()) > 0 ? (await fikaBtn.innerText()).trim() : "(missing)",
  };

  console.log("\n--- Filled Form Check ---");
  console.log(`Version:     ${actual.version}`);
  console.log(`Description: ${actual.descriptionLen} chars`);
  console.log(`Download:    ${actual.link}`);
  console.log(`SPT:         ${actual.spt}`);
  console.log(`VT URL:      ${actual.vtUrl}`);
  console.log(`VT Label:    ${actual.vtLabel}`);
  console.log(`Fika:        ${actual.fikaText}`);

  if (
    actual.version !== rel.version ||
    actual.descriptionLen === 0 ||
    actual.link !== rel.zipUrl ||
    actual.spt !== opts.sptConstraint ||
    actual.vtUrl !== rel.vtUrl
  ) {
    throw new Error("One or more form fields did not hold the expected value. Aborting submit.");
  }
}

async function askConfirm(question) {
  const rl = readline.createInterface({ input: process.stdin, output: process.stdout });
  try {
    const answer = await rl.question(question);
    return answer.trim().toLowerCase();
  } finally {
    rl.close();
  }
}

function escapeRegex(s) {
  return s.replace(/[.*+?^${}()|[\]\\]/g, "\\$&");
}

function sleep(ms) {
  return new Promise((resolve) => setTimeout(resolve, ms));
}

async function main() {
  const opts = parseArgs(process.argv.slice(2));
  if (!opts.modId) {
    throw new Error(
      "Missing Forge mod ID. Create the mod page on https://sp-mod.com first, then pass --mod-id <ID> (or set FORGE_MOD_ID)."
    );
  }

  console.log(`Checking GitHub Release for ${opts.repo}${opts.version ? ` (v${opts.version})` : " (latest)"}...`);
  const rel = await resolveReleaseData(opts);
  console.log(`Found release ${rel.tag}:`);
  console.log(`  ZIP: ${rel.zipUrl}`);
  console.log(`  VT:  ${rel.vtUrl}`);

  const existing = await getPublishedForgeVersions(opts.modId);
  if (existing.includes(rel.version)) {
    console.log(`\nVersion ${rel.version} is already published on Forge mod #${opts.modId}. Nothing to do.`);
    return;
  }

  const createUrl = `https://sp-mod.com/mod/${opts.modId}/version/create`;
  const ctx = await launchBrowser(opts);
  let keepOpen = opts.keepOpen;

  try {
    const page = ctx.pages()[0] ?? (await ctx.newPage());
    await ensureLoggedIn(page, createUrl);
    await fillAndVerifyForm(page, rel, opts);

    if (opts.dryRun) {
      console.log("\nDry run complete. Form is filled and left open for inspection.");
      keepOpen = true;
      await askConfirm("Press Enter to close the browser... ");
      return;
    }

    if (!opts.submit) {
      const ans = await askConfirm(
        `\nCheck the browser window. Press Enter to click "Create Version" for ${rel.version}, or type "n" to cancel: `
      );
      if (ans === "n" || ans === "no") {
        console.log("Cancelled. Nothing submitted.");
        keepOpen = false;
        return;
      }
    }

    const submitBtn = page.locator('main form button[type="submit"]', { hasText: /Create Version/i }).first();
    await submitBtn.click();
    console.log("Submitted. Waiting for Forge confirmation...");

    await page.waitForTimeout(4000);
    const bodyText = await page.locator("main").innerText().catch(() => "");
    const redirected = !page.url().includes("/version/create");

    if (!redirected) {
      console.warn("\nWarning: Forge remained on the create page. Check validation messages in the browser.");
      console.warn(bodyText.slice(0, 800));
      keepOpen = true;
      await askConfirm("Press Enter to close the browser after inspecting... ");
      process.exitCode = 1;
      return;
    }

    console.log(`\nSuccess! Redirected to: ${page.url()}`);

    for (let i = 0; i < 6; i++) {
      const after = await getPublishedForgeVersions(opts.modId).catch(() => []);
      if (after.includes(rel.version)) {
        console.log(`Confirmed via Forge API: v${rel.version} is live on mod #${opts.modId}.`);
        break;
      }
      await sleep(3000);
    }
  } finally {
    if (!keepOpen) {
      await ctx.close().catch(() => {});
    }
  }
}

main().catch((err) => {
  console.error(`\nError: ${err.message}`);
  process.exitCode = 1;
});
