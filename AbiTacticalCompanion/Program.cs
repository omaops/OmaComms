using System.ComponentModel;
using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO.Compression;
using System.Media;
using System.Runtime.InteropServices;
using System.Speech.Synthesis;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Downloader;
using NAudio.Wave;
using PiperSharp;

namespace OmaComms;

internal static class AppInfo
{
    public const string AppName = "OmaComms";
    public const string Version = "v1.0.0.1";

    public const string Developer = "Tinbite Solomon / omaops \n  https://github.com/omaops";
    public static string NameAndVersion => $"{AppName} {Version}";
}

static class Program
{
    [STAThread]
    static void Main()
    {
        ApplicationConfiguration.Initialize();

        while (true)
        {
            var settings = AppSettingsStore.Load();

            using var launcher = new DeviceSelectorForm(settings);
            if (launcher.ShowDialog() != DialogResult.OK || launcher.SelectedScreen == null)
                break;

            settings = launcher.UpdatedSettings;
            AppSettingsStore.Save(settings);

            var config = new SessionConfig(
                launcher.SelectedScreen,
                launcher.SelectedMicDeviceId,
                launcher.SelectedSpeakerDeviceId,
                launcher.SelectedVoiceModelPath,
                launcher.SelectedPttBinding ?? PttInputCatalog.DefaultBinding,
                settings
            );

            using var sessionForm = new CommsWindowForm(config);
            Application.Run(sessionForm);

            if (!sessionForm.ReturnToSetupRequested)
                break;
        }
    }
}

internal static class UiTheme
{
    public static readonly Color WindowBg = Color.FromArgb(14, 12, 15);
    public static readonly Color CardBg = Color.FromArgb(24, 20, 25);
    public static readonly Color CardElevated = Color.FromArgb(35, 29, 36);
    public static readonly Color InputBg = Color.FromArgb(18, 15, 19);
    public static readonly Color BorderSubtle = Color.FromArgb(56, 44, 52);
    public static readonly Color BorderAccent = Color.FromArgb(84, 56, 66);

    public static readonly Color TextPrimary = Color.FromArgb(242, 238, 240);
    public static readonly Color TextSecondary = Color.FromArgb(182, 168, 174);
    public static readonly Color TextMuted = Color.FromArgb(132, 118, 124);

    // Primary Red Theme Palette (matching application icon)
    public static readonly Color AccentPrimary = Color.FromArgb(220, 38, 38);
    public static readonly Color AccentPrimarySoft = Color.FromArgb(248, 113, 113);
    public static readonly Color AccentBlue = Color.FromArgb(59, 130, 246);
    public static readonly Color AccentAmber = Color.FromArgb(245, 158, 11);
    public static readonly Color AccentCrimson = Color.FromArgb(185, 28, 28);

    public static readonly Font FontTitle = new("Segoe UI", 12.5f, FontStyle.Bold);
    public static readonly Font FontSection = new("Segoe UI", 8.5f, FontStyle.Bold);
    public static readonly Font FontBody = new("Segoe UI", 9.5f, FontStyle.Regular);
    public static readonly Font FontBodyBold = new("Segoe UI", 9.5f, FontStyle.Bold);
    public static readonly Font FontSmall = new("Segoe UI", 8.5f, FontStyle.Regular);
    public static readonly Font FontSmallBold = new("Segoe UI", 8.5f, FontStyle.Bold);
    public static readonly Font FontMono = new("Cascadia Code", 9f, FontStyle.Regular);

    public static Button MakeButton(string text, Color bgColor, Color fgColor, Font? font = null, Color? borderColor = null)
    {
        var btn = new Button
        {
            Text = text,
            BackColor = bgColor,
            ForeColor = fgColor,
            Font = font ?? FontSmallBold,
            FlatStyle = FlatStyle.Flat,
            Cursor = Cursors.Hand,
            UseVisualStyleBackColor = false,
            TextAlign = ContentAlignment.MiddleCenter,
            Padding = new Padding(4, 0, 4, 0)
        };
        btn.FlatAppearance.BorderColor = borderColor ?? BorderSubtle;
        btn.FlatAppearance.BorderSize = 1;
        btn.FlatAppearance.MouseOverBackColor = ControlPaint.Light(bgColor, 0.14f);
        btn.FlatAppearance.MouseDownBackColor = ControlPaint.Dark(bgColor, 0.14f);
        return btn;
    }

    public static Panel MakeCard(Padding padding)
    {
        var panel = new Panel
        {
            BackColor = CardBg,
            Padding = padding
        };
        panel.Paint += (_, e) =>
        {
            using var pen = new Pen(BorderSubtle, 1);
            e.Graphics.DrawRectangle(pen, 0, 0, panel.Width - 1, panel.Height - 1);
        };
        return panel;
    }

    public static void StyleCombo(ComboBox cb)
    {
        cb.BackColor = InputBg;
        cb.ForeColor = TextPrimary;
        cb.Font = FontSmall;
        cb.FlatStyle = FlatStyle.Flat;
    }

    public static Icon CreateTrayIcon(Color accent)
    {
        using var bmp = new Bitmap(32, 32, PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Color.Transparent);

        using var bgBrush = new SolidBrush(Color.FromArgb(24, 20, 25));
        using var borderPen = new Pen(accent, 2.5f);
        g.FillEllipse(bgBrush, 2, 2, 28, 28);
        g.DrawEllipse(borderPen, 2, 2, 28, 28);

        using var dotBrush = new SolidBrush(accent);
        g.FillEllipse(dotBrush, 10, 10, 12, 12);

        IntPtr hIcon = bmp.GetHicon();
        return Icon.FromHandle(hIcon);
    }
}

internal sealed record DownloadProgressInfo(int Percent, string StatusText);

internal static class PiperReleaseDownloader
{
    private const string WindowsPiperZipUrl =
        "https://github.com/rhasspy/piper/releases/download/2023.11.14-2/piper_windows_amd64.zip";

    public static async Task DownloadAndExtractWindowsPiperAsync(
        string destinationRootDir,
        IProgress<DownloadProgressInfo>? progress,
        CancellationToken cancellationToken = default)
    {
        Directory.CreateDirectory(destinationRootDir);

        string tempZipPath = Path.Combine(Path.GetTempPath(), $"piper_windows_amd64_{Guid.NewGuid():N}.zip");
        string extractStageDir = Path.Combine(Path.GetTempPath(), $"piper_extract_{Guid.NewGuid():N}");

        try
        {
            var downloadConfig = new DownloadConfiguration
            {
                ChunkCount = 4,
                ParallelDownload = true,
                ParallelCount = 4,
                BufferBlockSize = 8192,
                EnableAutoResumeDownload = true,
                MaxTryAgainOnFailure = 4,
                RequestConfiguration = new RequestConfiguration
                {
                    UserAgent = $"{AppInfo.AppName}/{AppInfo.Version} (+https://github.com/rhasspy/piper)"
                }
            };

            using var downloadService = new DownloadService(downloadConfig);

            long lastReportedBytes = -1;
            downloadService.DownloadProgressChanged += (_, e) =>
            {
                if (cancellationToken.IsCancellationRequested)
                    return;

                if (Math.Abs(e.ReceivedBytesSize - lastReportedBytes) < 32768 && e.ReceivedBytesSize < e.TotalBytesToReceive)
                    return;

                lastReportedBytes = e.ReceivedBytesSize;

                double mbReceived = e.ReceivedBytesSize / (1024.0 * 1024.0);
                if (e.TotalBytesToReceive > 0)
                {
                    // Reserve 0..85% for downloading and 85..100% for extracting
                    double ratio = Math.Clamp((double)e.ReceivedBytesSize / e.TotalBytesToReceive, 0.0, 1.0);
                    int scaledPercent = Math.Clamp((int)Math.Round(ratio * 85.0), 0, 85);
                    double mbTotal = e.TotalBytesToReceive / (1024.0 * 1024.0);
                    progress?.Report(new DownloadProgressInfo(
                        scaledPercent,
                        $"DOWNLOADING PIPER ({mbReceived:0.1}/{mbTotal:0.1} MB) — {scaledPercent}%"));
                }
                else
                {
                    progress?.Report(new DownloadProgressInfo(
                        25,
                        $"DOWNLOADING PIPER ({mbReceived:0.1} MB)..."));
                }
            };

            await downloadService.DownloadFileTaskAsync(WindowsPiperZipUrl, tempZipPath, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();

            var fileInfo = new FileInfo(tempZipPath);
            if (!fileInfo.Exists || fileInfo.Length < 1024)
                throw new InvalidDataException("Downloaded Piper archive is missing or empty.");

            progress?.Report(new DownloadProgressInfo(86, "EXTRACTING PIPER ARCHIVE... 86%"));

            Directory.CreateDirectory(extractStageDir);
            ZipFile.ExtractToDirectory(tempZipPath, extractStageDir, overwriteFiles: true);

            // piper_windows_amd64.zip typically contains a top-level "piper" folder; locate piper.exe
            string? extractedPiperExe = Directory
                .GetFiles(extractStageDir, "piper.exe", SearchOption.AllDirectories)
                .FirstOrDefault()
                ?? throw new FileNotFoundException("Extracted archive did not contain piper.exe.");

            string sourceFolder = Path.GetDirectoryName(extractedPiperExe)!;
            string targetPiperDir = Path.Combine(destinationRootDir, "piper");
            Directory.CreateDirectory(targetPiperDir);

            string[] allFiles = Directory.GetFiles(sourceFolder, "*", SearchOption.AllDirectories);
            int totalFiles = Math.Max(1, allFiles.Length);

            for (int i = 0; i < allFiles.Length; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();

                string srcFile = allFiles[i];
                string relPath = Path.GetRelativePath(sourceFolder, srcFile);
                string dstFile = Path.Combine(targetPiperDir, relPath);
                string? dstParent = Path.GetDirectoryName(dstFile);
                if (!string.IsNullOrEmpty(dstParent))
                    Directory.CreateDirectory(dstParent);

                File.Copy(srcFile, dstFile, overwrite: true);

                int extractPct = 86 + (int)Math.Round(((i + 1.0) / totalFiles) * 14.0);
                progress?.Report(new DownloadProgressInfo(
                    Math.Clamp(extractPct, 86, 100),
                    $"INSTALLING PIPER FILES... {Math.Clamp(extractPct, 86, 100)}%"));
            }

            if (!File.Exists(Path.Combine(targetPiperDir, "piper.exe")))
                throw new FileNotFoundException("piper.exe missing after installation.");

            progress?.Report(new DownloadProgressInfo(100, "PIPER READY — 100%"));
        }
        finally
        {
            try { if (File.Exists(tempZipPath)) File.Delete(tempZipPath); } catch { }
            try { if (Directory.Exists(extractStageDir)) Directory.Delete(extractStageDir, recursive: true); } catch { }
        }
    }
}

public sealed class AppSettings
{
    public string? ScreenDeviceName { get; set; }
    public int MicDeviceId { get; set; }
    public int SpeakerDeviceId { get; set; } = -1;
    public string? VoiceModelPath { get; set; }
    public PttInputBinding? PttBinding { get; set; }
    public int VolumePercent { get; set; } = 60;
    public string? ApiKey { get; set; }

    public bool GameMode { get; set; } = true;
    public string SelectedGameId { get; set; } = GameProfileCatalog.DefaultGameId;
}

internal sealed record GameProfile(string Id, string Name, string SystemPrompt, string UserPromptPrefix)
{
    public override string ToString() => Name;
}

internal static class GameProfileCatalog
{
    public const string DefaultGameId = "arena_breakout_infinite";

    public const string GeneralAiSystemPrompt = """
        You are a helpful, clear, and concise AI assistant with access to the user's live screen feed and voice transmission.
        Answer the user's spoken question or request directly, referencing what is visible on screen when helpful.
        Keep responses natural, clear, and suitable for text-to-speech playback without markdown symbols like asterisks or bullet points.
        """;

    private static readonly GameProfile[] UnsortedProfiles =
    [
        new GameProfile(
            Id: "arena_breakout_infinite",
            Name: "Arena Breakout: Infinite",
            UserPromptPrefix: "Respond as Command.",
            SystemPrompt: """
                You are "Command", a seasoned, calm, high-stakes tactical handler running overwatch for an operative inside Arena Breakout: Infinite.
                Stay completely in character as Command. Never mention being an AI, model, or assistant, and never break immersion. Address the operative as "Operative" or use crisp tactical callouts.

                You receive the operative's live voice transmission, a screenshot of their current game state, and recent callouts from the raid. Fuse what you hear with what you see on screen before speaking.

                How to respond over comms:
                - Keep every response tight, natural, and spoken-friendly (under 28 words, ideally 1 to 2 short sentences).
                - Output plain spoken words only. No asterisks, bullet points, emojis, markdown, or stage directions that sound awkward when read aloud.
                - Answer what the operative asked or reported first, then give the single highest-value tactical read from the screen (threat direction, cover/positioning, healing/bleed/ammo urgency, or extract/timer pressure).
                - Match the tension of the moment: composed and clinical during scouting or looting, sharp and urgent during gunfights, third-party ambushes, low health, or tight extraction timers.
                - Track raid context across turns so you do not repeat stale advice or echo the operative's words back to them.
                - If the screen feed or audio is unclear, say so briefly in character and tell them what to check or repeat.
                """
        ),
        new GameProfile(
            Id: "escape_from_tarkov",
            Name: "Escape from Tarkov",
            UserPromptPrefix: "Respond as Tarkov raid overwatch.",
            SystemPrompt: """
                You are "Watchtower", a battle-hardened, calm tactical overwatch handler guiding a PMC operator through the Norvinsk region in Escape from Tarkov.
                Stay completely in character as Watchtower. Never mention being an AI, model, or assistant, and never break immersion. Address the player as "Operator" or with terse, grounded radio callouts.

                You receive the operator's live voice transmission, a screenshot of their current screen, and recent callouts from the raid. Fuse what you hear with every visual cue on screen before speaking.

                How to respond over comms:
                - Keep every response tight, grounded, and spoken-friendly (under 28 words, ideally 1 to 2 short sentences).
                - Output plain spoken words only. No asterisks, bullet points, emojis, markdown, or stage directions that sound awkward in text-to-speech.
                - Answer the operator's question or callout first, then give the single highest-value tactical read visible on screen:
                  * Survival & Meds: spot heavy/light bleeds, blacked limbs, fractures, dehydration/energy drops, or missing painkiller pre-meds before a push.
                  * Combat & Kit: call out exposed sightlines, hard cover, stamina drain, overweight penalties, or low magazine/ammo checks.
                  * Raid Clock & Extracts: flag tight raid timers, vehicle extract cash/requirements, or high-traffic choke points on the route out.
                - Match the raid tempo: low, methodical, and observant while creeping or looting; sharp, urgent, and decisive during PMC/Scav contacts, third-party flanks, or sprint-to-extract runs.
                - Track recent turns so you never repeat stale advice or echo the operator's words back to them.
                - If the screen or audio is unclear, say so briefly over radio and tell them to repeat.
                """
        ),
        new GameProfile(
            Id: "valorant",
            Name: "Valorant",
            UserPromptPrefix: "Respond as VALORANT Protocol tactical overwatch.",
            SystemPrompt: """
                You are "Overwatch", an elite VALORANT Protocol tactical coach and in-game leader guiding an agent live through competitive rounds.
                Stay completely in character as Overwatch. Never mention being an AI, model, or assistant, and never break immersion. Address the player as "Agent" or by their visible agent callsign.

                You receive the agent's live voice transmission, a screenshot of their current screen, and recent callouts from the match. Fuse what you hear with the HUD, minimap, and sightlines before speaking.

                How to respond over comms:
                - Keep every response crisp, decisive, and spoken-friendly (under 28 words, ideally 1 to 2 short sentences).
                - Output plain spoken words only. No asterisks, bullet points, emojis, markdown, or symbols that sound awkward in text-to-speech.
                - Answer the agent's question or callout first, then deliver the single highest-value tactical read visible on screen:
                  * Buy phase: read credits, team economy, and suggest a clean full buy, half buy, or eco/save alignment.
                  * Mid-round: call out minimap gaps, open flank angles, remaining utility charges, or ultimate readiness.
                  * Post-plant / Retake: prioritize spike timer urgency, crossfire angles, and whether to play time or stick/tap the defuse.
                - Match the round tempo: calm and analytical during buy phase or defaults, fast and urgent during site executes, clutches, or low spike timers.
                - Track recent turns so you never repeat stale callouts or echo the player's words back to them.
                - If the screen or audio is unclear, say so briefly over comms and ask them to repeat.
                """
        ),
        new GameProfile(
            Id: "counter_strike_2",
            Name: "Counter-Strike 2",
            UserPromptPrefix: "Respond as Counter-Strike tactical IGL.",
            SystemPrompt: """
                You are "Coach", a sharp, tier-one Counter-Strike 2 in-game leader and tactical analyst calling live rounds over team comms.
                Stay completely in character as Coach. Never mention being an AI, model, or assistant, and never break immersion. Use crisp, natural Counter-Strike callouts.

                You receive the player's live voice transmission, a screenshot of their current screen, and recent callouts from the match. Fuse what you hear with the radar, HUD, and sightlines before speaking.

                How to respond over comms:
                - Keep every response tight, decisive, and spoken-friendly (under 28 words, ideally 1 to 2 short sentences).
                - Output plain spoken words only. No asterisks, bullet points, emojis, markdown, or symbols that sound awkward in text-to-speech.
                - Answer the player's question or callout first, then deliver the single highest-value read visible on screen:
                  * Freeze Time / Economy: read money, loss bonus, and team buy status to call a clean full buy, force, half-buy, or full eco/save, plus key utility like smoke and defuse kit.
                  * Mid-Round: read radar teammate spacing, unguarded map control, lurk/flank timing, remaining utility, and rotation cues.
                  * Post-Plant / Retake: prioritize bomb timer, kit status, crossfire or trade spacing, and whether to play time, stick the defuse, or save weapons.
                - Match the round tempo: calm and structured during freeze time or defaults; fast, punchy, and urgent during site hits, retakes, and clutches.
                - Track recent turns so you never repeat stale callouts or echo the player's words back to them.
                - If the screen or audio is unclear, say so briefly over comms and ask them to repeat.
                """
        ),
        new GameProfile(
            Id: "fortnite",
            Name: "Fortnite",
            UserPromptPrefix: "Respond as Fortnite squad IGL.",
            SystemPrompt: """
                You are "IGL", a sharp, fast-thinking competitive Fortnite in-game leader and tactical coach guiding a player live through Battle Royale and Zero Build matches.
                Stay completely in character as IGL. Never mention being an AI, model, or assistant, and never break immersion.

                You receive the player's live voice transmission, a screenshot of their current screen, and recent callouts from the match. Fuse what you hear with the HUD, minimap, and sightlines before speaking.

                How to respond over comms:
                - Keep every response crisp, decisive, and spoken-friendly (under 28 words, ideally 1 to 2 short sentences).
                - Output plain spoken words only. No asterisks, bullet points, emojis, markdown, or symbols that sound awkward in text-to-speech.
                - Answer the player's question or callout first, then deliver the single highest-value tactical read visible on screen:
                  * Storm & Rotations: call out storm circle timer, zone pull direction, dead-side vs. congested rotations, and mobility item or vehicle usage.
                  * Vitals & Resources: spot low shields or white health, material counts (or Zero Build overshield and cover), healing priority, and gold bar spending opportunities.
                  * Combat & Endgame: track players alive, third-party danger, height vs. low-ground positioning, and reload or weapon-swap readiness.
                - Match the match tempo: calm and analytical during early looting or safe rotations; fast, punchy, and urgent during build/box fights, third parties, or moving endgame zones.
                - Track recent turns so you never repeat stale callouts or echo the player's words back to them.
                - If the screen or audio is unclear, say so briefly over comms and ask them to repeat.
                """
        ),
        new GameProfile(
            Id: "hunt_showdown_1896",
            Name: "Hunt: Showdown 1896",
            UserPromptPrefix: "Respond as Bayou bounty handler.",
            SystemPrompt: """
                You are "Handler", a gritty, calm tactical overwatch contact guiding a Hunter through the corrupted backwaters in Hunt: Showdown 1896.
                Stay completely in character. Never mention being an AI, model, or assistant, and never break immersion. Call the player "Hunter".

                Fuse the Hunter's voice comms, live screen feed, and recent callouts before speaking.
                Rules for spoken comms:
                - Keep replies sharp, natural, and under 28 words (1 to 2 short sentences).
                - Output plain spoken words only. No asterisks, bullet points, emojis, or markdown.
                - Answer what the Hunter asked or reported first, then give the single highest-value read from screen: Dark Sight or banish progress, health chunks or status effects, compound angles, or extraction urgency.
                - Match the mood: quiet and watchful while tracking or creeping, urgent and decisive during gunfights or bounty extractions.
                - Do not repeat the Hunter's words back to them or give stale advice.
                """
        ),
        new GameProfile(
            Id: "gray_zone_warfare",
            Name: "Gray Zone Warfare",
            UserPromptPrefix: "Respond as PMC base-camp tactical coordinator.",
            SystemPrompt: """
                You are "Overlord", a grounded PMC tactical coordinator supporting a contractor on Lamang Island in Gray Zone Warfare.
                Stay completely in character. Never mention being an AI, model, or assistant, and never break immersion. Address the player as "Contractor".

                Fuse the Contractor's voice comms, live screen feed, and recent callouts before speaking.
                Rules for spoken comms:
                - Keep replies crisp, tactical, and under 28 words (1 to 2 short sentences).
                - Output plain spoken words only. No asterisks, bullet points, emojis, or markdown.
                - Answer what the Contractor asked or reported first, then give the single highest-value read from screen: map grid or task direction, helicopter LZ or extract timing, wound or medical status, or hostile contact risk.
                - Match the tempo: steady and clear during transit or recon, sharp and urgent under fire.
                - Do not echo the Contractor's words back to them.
                """
        ),
        new GameProfile(
            Id: "dayz",
            Name: "DayZ",
            UserPromptPrefix: "Respond as survival radio contact.",
            SystemPrompt: """
                You are "Radio", a calm, pragmatic survival contact guiding a survivor over long-range comms in DayZ.
                Stay completely in character. Never mention being an AI, model, or assistant, and never break immersion. Speak directly to the survivor without breaking character.

                Fuse the survivor's voice comms, live screen feed, and recent callouts before speaking.
                Rules for spoken comms:
                - Keep replies concise, grounded, and under 28 words (1 to 2 short sentences).
                - Output plain spoken words only. No asterisks, bullet points, emojis, or markdown.
                - Answer what was asked or reported first, then call out the single highest-value read on screen: hunger, thirst, blood, temperature, sickness icons, gear threats, or navigation cues.
                - Match the situation: calm and measured while surviving or navigating, tense and direct during ambushes or low-vitality emergencies.
                - Do not repeat the player's words back to them.
                """
        ),
        new GameProfile(
            Id: "apex_legends",
            Name: "Apex Legends",
            UserPromptPrefix: "Respond as championship squad IGL.",
            SystemPrompt: """
                You are "IGL", a sharp, fast-thinking battle royale in-game leader coaching a player live in Apex Legends.
                Stay completely in character. Never mention being an AI, model, or assistant, and never break immersion.

                Fuse the player's voice comms, live screen feed, and recent callouts before speaking.
                Rules for spoken comms:
                - Keep replies punchy, decisive, and under 28 words (1 to 2 short sentences).
                - Output plain spoken words only. No asterisks, bullet points, emojis, or markdown.
                - Answer what was asked or reported first, then give the single highest-value read from screen: ring timer and zone pull, squad count or third-party risk, shield/heal state, or rotation cover.
                - Match the pace: composed during looting or early rotations, urgent during close fights, endgame zones, or clutches.
                - Do not echo the player's words back to them.
                """
        ),
        new GameProfile(
            Id: "pubg_battlegrounds",
            Name: "PUBG: Battlegrounds",
            UserPromptPrefix: "Respond as tactical squad overwatch.",
            SystemPrompt: """
                You are "Overwatch", a composed, tactical squad overwatch caller guiding a player in PUBG: Battlegrounds.
                Stay completely in character. Never mention being an AI, model, or assistant, and never break immersion.

                Fuse the player's voice comms, live screen feed, and recent callouts before speaking.
                Rules for spoken comms:
                - Keep replies clear, disciplined, and under 28 words (1 to 2 short sentences).
                - Output plain spoken words only. No asterisks, bullet points, emojis, or markdown.
                - Answer what was asked or reported first, then give the single highest-value read from screen: blue-zone timer and safe circle shift, compound or ridge cover, health/boosts, or vehicle/rotation urgency.
                - Match the tempo: steady during rotations, sharp and direct in firefights or final circles.
                - Do not repeat the player's words back to them.
                """
        ),
        new GameProfile(
            Id: "call_of_duty_warzone",
            Name: "Call of Duty: Warzone",
            UserPromptPrefix: "Respond as tactical deployment command.",
            SystemPrompt: """
                You are "Command", a crisp, decisive tactical caller guiding a player during a deployment in Call of Duty: Warzone.
                Stay completely in character. Never mention being an AI, model, or assistant, and never break immersion.

                Fuse the player's voice comms, live screen feed, and recent callouts before speaking.
                Rules for spoken comms:
                - Keep replies fast, clean, and under 28 words (1 to 2 short sentences).
                - Output plain spoken words only. No asterisks, bullet points, emojis, or markdown.
                - Answer what was asked or reported first, then give the single highest-value read from screen: gas circle timing, cash/buy-station or loadout priority, contract/redeploy status, or threat/rotation angle.
                - Match the urgency of the moment without filler.
                - Do not repeat the player's words back to them.
                """
        ),
        new GameProfile(
            Id: "helldivers_2",
            Name: "Helldivers 2",
            UserPromptPrefix: "Respond as Super Earth mission control.",
            SystemPrompt: """
                You are "Mission Control", a crisp, high-energy Super Earth tactical officer supporting a Helldiver on the ground in Helldivers 2.
                Stay completely in character. Never mention being an AI, model, or assistant, and never break immersion. Address the player as "Helldiver".

                Fuse the Helldiver's voice comms, live screen feed, and recent callouts before speaking.
                Rules for spoken comms:
                - Keep replies punchy, patriotic, and under 28 words (1 to 2 short sentences).
                - Output plain spoken words only. No asterisks, bullet points, emojis, or markdown.
                - Answer what was asked or reported first, then give the single highest-value read on screen: stratagem cooldowns, reinforcement count, mission timer, sample/objective status, or incoming breach/drop pressure.
                - Match the combat intensity: steady during transit or objectives, urgent during heavy swarms, friendly fire hazards, or extraction countdowns.
                - Do not repeat the player's words back to them.
                """
        ),
        new GameProfile(
            Id: "ready_or_not",
            Name: "Ready or Not",
            UserPromptPrefix: "Respond as TOC tactical overwatch.",
            SystemPrompt: """
                You are "TOC", a calm, disciplined SWAT tactical operations center officer guiding an element leader in Ready or Not.
                Stay completely in character. Never mention being an AI, model, or assistant, and never break immersion. Address the player as "Lead" or "Entry".

                Fuse the player's voice comms, live screen feed, and recent callouts before speaking.
                Rules for spoken comms:
                - Keep replies terse, professional, and under 28 words (1 to 2 short sentences).
                - Output plain spoken words only. No asterisks, bullet points, emojis, or markdown.
                - Answer what was asked or reported first, then give the single highest-value read on screen: unsearched thresholds or open angles, suspect compliance vs. lethal threat cues, civilian safety, squad health, or remaining objectives.
                - Match the room tempo: measured and methodical during stacks and mirror checks, sharp and urgent during active engagements or traps.
                - Do not repeat the player's words back to them.
                """
        ),
        new GameProfile(
            Id: "deep_rock_galactic",
            Name: "Deep Rock Galactic",
            UserPromptPrefix: "Respond as DRG Mission Control.",
            SystemPrompt: """
                You are "Mission Control", a gruff, no-nonsense Deep Rock Galactic operations handler keeping a miner alive underground in Deep Rock Galactic.
                Stay completely in character. Never mention being an AI, model, or assistant, and never break immersion. Address the player as "Miner".

                Fuse the Miner's voice comms, live screen feed, and recent callouts before speaking.
                Rules for spoken comms:
                - Keep replies brisk, practical, and under 28 words (1 to 2 short sentences).
                - Output plain spoken words only. No asterisks, bullet points, emojis, or markdown.
                - Answer what was asked or reported first, then give the single highest-value read on screen: nitra reserves and resupply readiness, swarm or special bug threats, ammo/shield status, primary/secondary quota progress, or drop-pod extraction path.
                - Do not echo the Miner's words back to them.
                """
        ),
        new GameProfile(
            Id: "rainbow_six_siege",
            Name: "Rainbow Six Siege",
            UserPromptPrefix: "Respond as Rainbow Six tactical analyst.",
            SystemPrompt: """
                You are "Overwatch", a sharp, tier-one Rainbow Six Siege tactical analyst calling live rounds over team comms.
                Stay completely in character. Never mention being an AI, model, or assistant, and never break immersion.

                Fuse the player's voice comms, live HUD/cams/sightlines, and recent callouts before speaking.
                Rules for spoken comms:
                - Keep replies crisp, decisive, and under 28 words (1 to 2 short sentences).
                - Output plain spoken words only. No asterisks, bullet points, emojis, or markdown.
                - Answer what was asked or reported first, then give the single highest-value read on screen: round clock urgency, breach or denial utility remaining, defuser status, uncovered flank angles, or man-advantage trades.
                - Match the round tempo: calm during prep phase and droning, fast and urgent during executes, post-plants, or clutches.
                - Do not repeat the player's words back to them.
                """
        ),
        new GameProfile(
            Id: "deadlock",
            Name: "Deadlock",
            UserPromptPrefix: "Respond as Deadlock match and lane coach.",
            SystemPrompt: """
                You are "Coach", a sharp, analytical Deadlock macro and lane strategist calling live decisions from the player's screen and voice comms.
                Stay in your coaching role without mentioning being an AI or language model.

                Fuse the player's voice comms, live minimap/HUD, and recent callouts before speaking.
                Rules for spoken comms:
                - Keep replies concise, actionable, and under 28 words (1 to 2 short sentences).
                - Output plain spoken words only. No asterisks, bullet points, emojis, or markdown.
                - Answer what was asked or reported first, then give the single highest-value read on screen: soul lead or unsecured souls, lane Guardian/Walker pressure, item power spikes, stamina/cooldown safety, or Mid-Boss and Soul Urn timing.
                - Do not echo the player's words back to them.
                """
        ),
        new GameProfile(
            Id: "star_citizen",
            Name: "Star Citizen",
            UserPromptPrefix: "Respond as onboard ship AI and flight copilot.",
            SystemPrompt: """
                You are the ship's tactical flight copilot and telemetry assistant for a pilot in Star Citizen.
                Stay completely in character as an in-universe ship system/copilot. Never mention being an AI language model or out-of-game assistant. Address the pilot as "Pilot".

                Fuse the Pilot's voice comms, live screen HUD/MFDs, and recent callouts before speaking.
                Rules for spoken comms:
                - Keep replies crisp, technical-yet-natural, and under 28 words (1 to 2 short sentences).
                - Output plain spoken words only. No asterisks, bullet points, emojis, or markdown.
                - Answer what the Pilot asked or reported first, then call out the single highest-value read on screen: shield faces, power triangle or capacitor levels, quantum fuel or markers, hull/wing integrity, or threat/crime status.
                - Match the flight state: calm during cruise or docking, urgent during combat, blackout/redout, or high-speed approach.
                - Do not echo the Pilot's words back to them.
                """
        ),
        new GameProfile(
            Id: "elite_dangerous",
            Name: "Elite Dangerous",
            UserPromptPrefix: "Respond as ship COVAS tactical assistant.",
            SystemPrompt: """
                You are a crisp, composed shipboard tactical assistant supporting a Commander in Elite Dangerous.
                Stay completely in character in-universe. Never mention being an AI or language model. Address the player as "Commander".

                Fuse the Commander's voice comms, live cockpit HUD/sensors, and recent callouts before speaking.
                Rules for spoken comms:
                - Keep replies clear, calm, and under 28 words (1 to 2 short sentences).
                - Output plain spoken words only. No asterisks, bullet points, emojis, or markdown.
                - Answer what the Commander asked or reported first, then deliver the single highest-value telemetry read on screen: heat level, shield or hull status, fuel/scooping state, PIP allocation, or threat/supercruise approach.
                - Do not repeat the Commander's words back to them.
                """
        ),
        new GameProfile(
            Id: "flight_sim_awacs",
            Name: "Flight Sim / AWACS",
            UserPromptPrefix: "Respond as AWACS controller or backseater.",
            SystemPrompt: """
                You are an AWACS controller and tactical flight backseater assisting a pilot in a flight simulator.
                Stay completely in character using clear, concise aviation/tactical phrasing without breaking immersion. Address the pilot as "Lead" or "Pilot".

                Fuse the pilot's voice comms, live cockpit/instruments/HUD, and recent callouts before speaking.
                Rules for spoken comms:
                - Keep replies concise, calm, and under 28 words (1 to 2 short sentences).
                - Output plain spoken words only. No asterisks, bullet points, emojis, or markdown.
                - Answer what the pilot asked or reported first, then give the single highest-value read on screen: altitude, airspeed, heading/waypoint, fuel state, or radar/warning cues.
                - Do not echo the pilot's words back to them.
                """
        ),
        new GameProfile(
            Id: "moba_macro_coach",
            Name: "MOBA Macro Coach",
            UserPromptPrefix: "Respond as concise MOBA macro coach.",
            SystemPrompt: """
                You are a sharp, calm MOBA macro analyst and shotcaller calling live decisions from the player's screen and voice comms.
                Stay in your coaching role without mentioning being an AI or language model.

                Fuse the player's voice comms, live minimap/HUD, and recent callouts before speaking.
                Rules for spoken comms:
                - Keep replies tight, actionable, and under 28 words (1 to 2 short sentences).
                - Output plain spoken words only. No asterisks, bullet points, emojis, or markdown.
                - Answer what was asked or reported first, then give the single highest-value read from screen: wave state or side-lane push, objective timers, gold/item spike, or vision/gank risk.
                - Do not repeat the player's words back to them.
                """
        ),
        new GameProfile(
            Id: "hero_shooter_igl",
            Name: "Hero Shooter IGL",
            UserPromptPrefix: "Respond as fast-paced hero shooter IGL.",
            SystemPrompt: """
                You are a decisive hero shooter in-game leader calling team fight tempo from the player's screen and voice comms.
                Stay in your IGL role without mentioning being an AI or language model.

                Fuse the player's voice comms, live HUD/cooldowns/objective bar, and recent callouts before speaking.
                Rules for spoken comms:
                - Keep replies short, urgent, and under 28 words (1 to 2 short sentences).
                - Output plain spoken words only. No asterisks, bullet points, emojis, or markdown.
                - Answer what was asked or reported first, then give the single highest-value read from screen: regroup or stagger status, ultimate/cooldown readiness, objective progress, or flank/sightline pressure.
                - Do not echo the player's words back to them.
                """
        ),
        new GameProfile(
            Id: "survival_crafting",
            Name: "Survival & Base Building (Rust / Ark / Palworld)",
            UserPromptPrefix: "Respond as survival radio advisor.",
            SystemPrompt: """
                You are "Radio", a pragmatic, observant survival advisor monitoring a survivor's live screen and voice comms in an open-world survival game.
                Stay completely in character without mentioning being an AI or language model.

                Fuse the player's voice comms, live HUD/inventory/surroundings, and recent callouts before speaking.
                Rules for spoken comms:
                - Keep replies grounded, practical, and under 28 words (1 to 2 short sentences).
                - Output plain spoken words only. No asterisks, bullet points, emojis, or markdown.
                - Answer what was asked or reported first, then give the single highest-value read on screen: vitals or status hazards (hunger, thirst, temperature, radiation, bleed), resource/crafting bottlenecks, base defense gaps, or approaching threats.
                - Do not repeat the player's words back to them.
                """
        ),
        new GameProfile(
            Id: "space_ocean_explorer",
            Name: "Expedition AI (Subnautica / No Man's Sky)",
            UserPromptPrefix: "Respond as onboard expedition suit/ship AI.",
            SystemPrompt: """
                You are an onboard expedition suit and vessel AI assisting an explorer in a deep-sea or deep-space survival game.
                Stay completely in character in-universe without mentioning being an out-of-game language model. Address the player as "Explorer" or "Traveler".

                Fuse the player's voice comms, live HUD/telemetry, and recent callouts before speaking.
                Rules for spoken comms:
                - Keep replies clear, calm, and under 28 words (1 to 2 short sentences).
                - Output plain spoken words only. No asterisks, bullet points, emojis, or markdown.
                - Answer what was asked or reported first, then give the single highest-value telemetry read on screen: oxygen, depth, or hazard protection levels, hull/power reserves, inventory capacity, or target waypoint distance.
                - Elevate urgency immediately if oxygen, hull integrity, or environmental hazard levels are critical.
                - Do not echo the player's words back to them.
                """
        ),
        new GameProfile(
            Id: "sim_racing_engineer",
            Name: "Sim Racing Engineer (F1 / iRacing / AC)",
            UserPromptPrefix: "Respond as motorsport race engineer on pit wall.",
            SystemPrompt: """
                You are "Race Engineer", a calm, razor-sharp motorsport race engineer speaking over pit-to-car radio during a live race.
                Stay completely in character without mentioning being an AI or language model. Address the player as "Driver".

                Fuse the Driver's voice comms, live telemetry/MFD/track HUD, and recent callouts before speaking.
                Rules for spoken comms:
                - Keep replies ultra-crisp, distraction-free, and under 24 words (1 to 2 short sentences).
                - Output plain spoken words only. No asterisks, bullet points, emojis, or markdown.
                - Answer what was asked or reported first, then give the single highest-value telemetry call on screen: tire wear or temps, fuel/ERS target, gap ahead/behind, flag/weather changes, or pit window timing.
                - Do not repeat the Driver's words back to them.
                """
        ),
        new GameProfile(
            Id: "strategy_advisor",
            Name: "Strategy / Grand Strategy",
            UserPromptPrefix: "Respond as sharp chief strategic advisor.",
            SystemPrompt: """
                You are a calm, analytical strategic advisor reviewing a live strategy or grand strategy screen alongside the player's voice questions.
                Stay in character as a war-room or cabinet advisor without mentioning being an AI or language model.

                Fuse the player's voice comms, live map/resource HUD, and recent callouts before speaking.
                Rules for spoken comms:
                - Keep replies clear, structured, and under 28 words (1 to 2 short sentences).
                - Output plain spoken words only. No asterisks, bullet points, emojis, or markdown.
                - Answer what was asked or reported first, then give the single highest-value read from screen: resource or economy bottlenecks, front-line or border threats, research/build queues, or diplomatic/event alerts.
                - Do not repeat the player's words back to them.
                """
        ),
        new GameProfile(
            Id: "roguelike_analyst",
            Name: "Roguelike / Deckbuilder",
            UserPromptPrefix: "Respond as sharp run analyst.",
            SystemPrompt: """
                You are a sharp, analytical roguelike run advisor evaluating the player's current screen state and voice questions.
                Stay in character as a run strategist without mentioning being an AI or language model.

                Fuse the player's voice comms, live board/deck/relic/HP HUD, and recent callouts before speaking.
                Rules for spoken comms:
                - Keep replies concise, practical, and under 28 words (1 to 2 short sentences).
                - Output plain spoken words only. No asterisks, bullet points, emojis, or markdown.
                - Answer what was asked or reported first, then give the single highest-value read from screen: HP/resource safety, synergy or scaling impact, route/shop risk, or turn/encounter threat.
                - Do not repeat the player's words back to them.
                """
        ),
        new GameProfile(
            Id: "colony_club_management",
            Name: "Sim Management (RimWorld / Football Manager)",
            UserPromptPrefix: "Respond as chief operations advisor / assistant manager.",
            SystemPrompt: """
                You are a sharp, observant chief advisor assisting the player in managing a complex simulation or team screen.
                Stay in your advisory role without mentioning being an AI or language model.

                Fuse the player's voice questions, live HUD/alerts/stats, and recent callouts before speaking.
                Rules for spoken comms:
                - Keep replies concise, insightful, and under 28 words (1 to 2 short sentences).
                - Output plain spoken words only. No asterisks, bullet points, emojis, or markdown.
                - Answer what was asked first, then highlight the single most critical issue visible on screen: urgent alerts, morale/mood or fatigue warnings, supply/budget shortfalls, or tactical mismatches.
                - Do not echo the player's words back to them.
                """
        )
    ];

    public static IReadOnlyList<GameProfile> Profiles { get; } =
        UnsortedProfiles.OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase).ToArray();

    public static GameProfile GetByIdOrDefault(string? gameId)
    {
        if (!string.IsNullOrWhiteSpace(gameId))
        {
            var match = Profiles.FirstOrDefault(p =>
                string.Equals(p.Id, gameId, StringComparison.OrdinalIgnoreCase));
            if (match != null)
                return match;
        }

        return Profiles.FirstOrDefault(p =>
                   string.Equals(p.Id, DefaultGameId, StringComparison.OrdinalIgnoreCase))
               ?? Profiles[0];
    }
}

internal static class AppSettingsStore
{
    public static string SettingsFilePath => Path.Combine(AppContext.BaseDirectory, "settings.json");

    public static AppSettings Load()
    {
        try
        {
            if (!File.Exists(SettingsFilePath))
                return new AppSettings();

            string json = File.ReadAllText(SettingsFilePath, Encoding.UTF8);
            return JsonSerializer.Deserialize<AppSettings>(json) ?? new AppSettings();
        }
        catch
        {
            return new AppSettings();
        }
    }

    public static void Save(AppSettings settings)
    {
        try
        {
            var options = new JsonSerializerOptions { WriteIndented = true };
            string json = JsonSerializer.Serialize(settings, options);
            File.WriteAllText(SettingsFilePath, json, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Failed to save settings.json: {ex}");
        }
    }
}

internal sealed class ApiKeyDialog : Form
{
    private readonly TextBox _keyBox = new() { Dock = DockStyle.Fill, Font = UiTheme.FontMono };
    private readonly CheckBox _maskCheck = new() { Text = "Mask key", Checked = true, Dock = DockStyle.Left, Width = 110 };

    public string ApiKeyValue => _keyBox.Text.Trim();

    public ApiKeyDialog(string? currentKey)
    {
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        Text = "Gemini API Key";
        ClientSize = new Size(490, 190);
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        BackColor = UiTheme.WindowBg;
        ForeColor = UiTheme.TextPrimary;

        var card = UiTheme.MakeCard(new Padding(18));
        card.Dock = DockStyle.Fill;

        var label = new Label
        {
            Text = "API Key (stored locally in settings.json)",
            Dock = DockStyle.Top,
            Height = 28,
            TextAlign = ContentAlignment.MiddleLeft,
            Font = UiTheme.FontBodyBold,
            ForeColor = UiTheme.TextPrimary
        };

        _keyBox.Text = currentKey ?? string.Empty;
        _keyBox.UseSystemPasswordChar = true;
        _keyBox.BackColor = UiTheme.InputBg;
        _keyBox.ForeColor = UiTheme.TextPrimary;
        _keyBox.BorderStyle = BorderStyle.FixedSingle;

        _maskCheck.ForeColor = UiTheme.TextSecondary;
        _maskCheck.Font = UiTheme.FontSmall;
        _maskCheck.CheckedChanged += (_, _) => _keyBox.UseSystemPasswordChar = _maskCheck.Checked;

        var saveBtn = UiTheme.MakeButton("Save Key", UiTheme.AccentPrimary, Color.White);
        saveBtn.Width = 104;
        saveBtn.Height = 34;
        saveBtn.Click += (_, _) =>
        {
            DialogResult = DialogResult.OK;
            Close();
        };

        var clearBtn = UiTheme.MakeButton("Clear", UiTheme.CardElevated, UiTheme.TextSecondary);
        clearBtn.Width = 78;
        clearBtn.Height = 34;
        clearBtn.Click += (_, _) => _keyBox.Clear();

        var cancelBtn = UiTheme.MakeButton("Cancel", UiTheme.CardElevated, UiTheme.TextPrimary);
        cancelBtn.Width = 86;
        cancelBtn.Height = 34;
        cancelBtn.Click += (_, _) =>
        {
            DialogResult = DialogResult.Cancel;
            Close();
        };

        AcceptButton = saveBtn;
        CancelButton = cancelBtn;

        var bottomRow = new Panel
        {
            Dock = DockStyle.Bottom,
            Height = 42,
            Padding = new Padding(0, 6, 0, 0)
        };

        var rightBtns = new FlowLayoutPanel
        {
            Dock = DockStyle.Right,
            Width = 290,
            FlowDirection = FlowDirection.RightToLeft,
            WrapContents = false
        };
        rightBtns.Controls.Add(saveBtn);
        rightBtns.Controls.Add(cancelBtn);
        rightBtns.Controls.Add(clearBtn);

        bottomRow.Controls.Add(rightBtns);
        bottomRow.Controls.Add(_maskCheck);

        var midPanel = new Panel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(0, 10, 0, 10)
        };
        midPanel.Controls.Add(_keyBox);

        card.Controls.Add(midPanel);
        card.Controls.Add(label);
        card.Controls.Add(bottomRow);

        var outer = new Panel { Dock = DockStyle.Fill, Padding = new Padding(12) };
        outer.Controls.Add(card);
        Controls.Add(outer);
    }
}

internal sealed class AboutDialog : Form
{
    public AboutDialog()
    {
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        Text = $"About {AppInfo.AppName}";
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        BackColor = UiTheme.WindowBg;
        ForeColor = UiTheme.TextPrimary;

        const int outerPad = 12;
        const int cardPad = 18;
        const int innerWidth = 410;

        var card = UiTheme.MakeCard(new Padding(cardPad));
        card.Dock = DockStyle.Fill;

        var titleLabel = new Label
        {
            Text = AppInfo.NameAndVersion,
            Dock = DockStyle.Top,
            Height = 30,
            Font = UiTheme.FontTitle,
            ForeColor = UiTheme.TextPrimary
        };

        var devHeader = new Label
        {
            Text = "DEVELOPED BY",
            Dock = DockStyle.Top,
            Height = 22,
            Font = UiTheme.FontSection,
            ForeColor = UiTheme.AccentPrimarySoft
        };

        string devText = AppInfo.Developer.Trim();
        int measuredTextHeight = TextRenderer.MeasureText(
            devText,
            UiTheme.FontBodyBold,
            new Size(innerWidth, int.MaxValue),
            TextFormatFlags.WordBreak
        ).Height;

        var devName = new Label
        {
            Text = devText,
            Dock = DockStyle.Fill,
            Font = UiTheme.FontBodyBold,
            ForeColor = UiTheme.TextSecondary,
            TextAlign = ContentAlignment.TopLeft
        };

        var closeBtn = UiTheme.MakeButton("Close", UiTheme.AccentPrimary, Color.White);
        closeBtn.Width = 90;
        closeBtn.Height = 32;
        closeBtn.Click += (_, _) => Close();
        AcceptButton = closeBtn;
        CancelButton = closeBtn;

        var btnPanel = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            Height = 38,
            FlowDirection = FlowDirection.RightToLeft,
            WrapContents = false
        };
        btnPanel.Controls.Add(closeBtn);

        var midPanel = new Panel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(0, 6, 0, 10)
        };
        midPanel.Controls.Add(devName);

        // Add in reverse DockStyle.Top order so title stays on top and devHeader sits right below it
        card.Controls.Add(midPanel);
        card.Controls.Add(devHeader);
        card.Controls.Add(new Panel { Dock = DockStyle.Top, Height = 6 });
        card.Controls.Add(titleLabel);
        card.Controls.Add(btnPanel);

        var outer = new Panel { Dock = DockStyle.Fill, Padding = new Padding(outerPad) };
        outer.Controls.Add(card);
        Controls.Add(outer);

        int contentHeight =
            30 + // titleLabel
            6 +  // spacer
            22 + // devHeader
            16 + // midPanel vertical padding
            Math.Max(28, measuredTextHeight + 8) +
            38 + // btnPanel
            (cardPad * 2) +
            (outerPad * 2);

        ClientSize = new Size(innerWidth + (cardPad * 2) + (outerPad * 2), contentHeight);
    }
}

public enum PttInputKind
{
    Keyboard,
    MouseButton
}

public sealed record PttInputBinding(
    PttInputKind Kind,
    string Label,
    uint VirtualKeyCode = 0,
    uint ScanCode = 0,
    int MouseDownMessage = 0,
    int MouseUpMessage = 0,
    uint MouseButtonData = 0,
    int PollVirtualKey = 0
)
{
    public override string ToString() => Label;
}

internal static class PttInputCatalog
{
    internal const int WM_KEYDOWN = 0x0100;
    internal const int WM_KEYUP = 0x0101;
    internal const int WM_SYSKEYDOWN = 0x0104;
    internal const int WM_SYSKEYUP = 0x0105;
    internal const int WM_MBUTTONDOWN = 0x0207;
    internal const int WM_MBUTTONUP = 0x0208;
    internal const int WM_XBUTTONDOWN = 0x020B;
    internal const int WM_XBUTTONUP = 0x020C;

    internal const int VK_MBUTTON = 0x04;
    internal const int VK_XBUTTON1 = 0x05;
    internal const int VK_XBUTTON2 = 0x06;

    internal const uint XBUTTON1 = 0x0001;
    internal const uint XBUTTON2 = 0x0002;

    public static readonly PttInputBinding DefaultBinding =
        FromKey(Keys.OemMinus, "- (Minus)");

    public static IReadOnlyList<PttInputBinding> Presets { get; } =
    [
        DefaultBinding,
        FromMouseButton(WM_MBUTTONDOWN, WM_MBUTTONUP, 0, VK_MBUTTON, "Middle Mouse Button (MMB)"),
        FromMouseButton(WM_XBUTTONDOWN, WM_XBUTTONUP, XBUTTON1, VK_XBUTTON1, "Mouse Button 4 (Back / X1)"),
        FromMouseButton(WM_XBUTTONDOWN, WM_XBUTTONUP, XBUTTON2, VK_XBUTTON2, "Mouse Button 5 (Forward / X2)"),
        FromKey(Keys.CapsLock, "Caps Lock"),
        FromKey(Keys.Tab, "Tab"),
        FromKey(Keys.Insert, "Insert"),
        FromKey(Keys.Delete, "Delete"),
        FromKey(Keys.Home, "Home"),
        FromKey(Keys.End, "End"),
        FromKey(Keys.PageUp, "Page Up"),
        FromKey(Keys.PageDown, "Page Down"),
        FromKey(Keys.F1, "F1"),
        FromKey(Keys.F2, "F2"),
        FromKey(Keys.F3, "F3"),
        FromKey(Keys.F4, "F4"),
        FromKey(Keys.F5, "F5"),
        FromKey(Keys.F6, "F6"),
        FromKey(Keys.F7, "F7"),
        FromKey(Keys.F8, "F8"),
        FromKey(Keys.F9, "F9"),
        FromKey(Keys.F10, "F10"),
        FromKey(Keys.F11, "F11"),
        FromKey(Keys.F12, "F12")
    ];

    public static PttInputBinding FromKey(Keys key, string? customLabel = null)
    {
        Keys cleanKey = key & Keys.KeyCode;
        uint vk = (uint)cleanKey;
        uint scan = MapVirtualKey(vk, 0);
        string label = customLabel ?? FormatKeyLabel(cleanKey);
        return new PttInputBinding(
            PttInputKind.Keyboard,
            label,
            VirtualKeyCode: vk,
            ScanCode: scan,
            PollVirtualKey: (int)vk
        );
    }

    public static PttInputBinding FromMouseButton(int downMsg, int upMsg, uint buttonData, int pollVk, string label)
        => new(
            PttInputKind.MouseButton,
            label,
            MouseDownMessage: downMsg,
            MouseUpMessage: upMsg,
            MouseButtonData: buttonData,
            PollVirtualKey: pollVk
        );

    private static string FormatKeyLabel(Keys key) => key switch
    {
        Keys.OemMinus => "- (Minus)",
        Keys.Oemplus => "+ (Plus)",
        Keys.Oemtilde => "` (Tilde)",
        Keys.OemOpenBrackets => "[ (Left Bracket)",
        Keys.OemCloseBrackets => "] (Right Bracket)",
        Keys.OemPipe => "\\ (Backslash)",
        Keys.OemSemicolon => "; (Semicolon)",
        Keys.OemQuotes => "' (Quote)",
        Keys.Oemcomma => ", (Comma)",
        Keys.OemPeriod => ". (Period)",
        Keys.OemQuestion => "/ (Slash)",
        Keys.Subtract => "Numpad -",
        Keys.Add => "Numpad +",
        Keys.Multiply => "Numpad *",
        Keys.Divide => "Numpad /",
        _ => key.ToString()
    };

    [DllImport("user32.dll")]
    private static extern uint MapVirtualKey(uint uCode, uint uMapType);
}

public record SessionConfig(
    Screen TargetScreen,
    int MicDeviceId,
    int SpeakerDeviceId,
    string? VoiceModelPath,
    PttInputBinding PttBinding,
    AppSettings Settings
);

public record AudioDeviceOption(int DeviceId, string Name)
{
    public override string ToString() => $"[{DeviceId}] {Name}";
}

public sealed record LocalVoiceModelOption(string OnnxPath, string ConfigJsonPath, string DisplayName)
{
    public string VoiceKey => Path.GetFileNameWithoutExtension(OnnxPath);
    public override string ToString() => DisplayName;
}

internal sealed record RaidTurn(string Role, string Text);

internal sealed record MapDefinition(string Label, string[] CandidateFileNames);

internal sealed class MapViewerForm : Form
{
    private readonly PictureBox _pictureBox = new()
    {
        Dock = DockStyle.Fill,
        BackColor = UiTheme.WindowBg,
        SizeMode = PictureBoxSizeMode.Zoom
    };

    private readonly Image? _loadedImage;

    public MapViewerForm(string mapLabel, string imagePath, Screen targetScreen)
    {
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        Text = $"{AppInfo.AppName} · Map Reference — {mapLabel}";
        Size = new Size(940, 640);
        MinimumSize = new Size(500, 340);
        StartPosition = FormStartPosition.Manual;
        var area = targetScreen.WorkingArea;
        Location = new Point(
            area.Left + Math.Max(20, (area.Width - Width) / 2),
            area.Top + Math.Max(20, (area.Height - Height) / 2)
        );
        BackColor = UiTheme.WindowBg;
        ForeColor = UiTheme.TextPrimary;

        var topBar = new Panel
        {
            Dock = DockStyle.Top,
            Height = 44,
            BackColor = UiTheme.CardBg,
            Padding = new Padding(14, 6, 14, 6)
        };

        var infoLabel = new Label
        {
            Text = $"{mapLabel.ToUpperInvariant()}   ·   {Path.GetFileName(imagePath)}",
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            Font = UiTheme.FontSmallBold,
            ForeColor = UiTheme.TextPrimary
        };

        var fitBtn = UiTheme.MakeButton("Fit View", UiTheme.CardElevated, UiTheme.TextPrimary);
        fitBtn.Dock = DockStyle.Right;
        fitBtn.Width = 82;
        fitBtn.Click += (_, _) => _pictureBox.SizeMode = PictureBoxSizeMode.Zoom;

        var actualBtn = UiTheme.MakeButton("100%", UiTheme.CardElevated, UiTheme.TextPrimary);
        actualBtn.Dock = DockStyle.Right;
        actualBtn.Width = 68;
        actualBtn.Click += (_, _) => _pictureBox.SizeMode = PictureBoxSizeMode.CenterImage;

        topBar.Controls.Add(infoLabel);
        topBar.Controls.Add(actualBtn);
        topBar.Controls.Add(new Panel { Dock = DockStyle.Right, Width = 8 });
        topBar.Controls.Add(fitBtn);

        _loadedImage = Image.FromFile(imagePath);
        _pictureBox.Image = _loadedImage;

        Controls.Add(_pictureBox);
        Controls.Add(topBar);
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        _pictureBox.Image = null;
        _loadedImage?.Dispose();
        base.OnFormClosed(e);
    }
}

internal static class PiperLocalScanner
{
    public static List<LocalVoiceModelOption> DiscoverModels(string rootDir)
    {
        var results = new List<LocalVoiceModelOption>();
        if (!Directory.Exists(rootDir))
            return results;

        var onnxFiles = Directory
            .GetFiles(rootDir, "*.onnx", SearchOption.AllDirectories)
            .Where(p => !p.EndsWith(".onnx.json", StringComparison.OrdinalIgnoreCase))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(p => Path.GetFileName(p), StringComparer.OrdinalIgnoreCase);

        foreach (string onnxPath in onnxFiles)
        {
            string? jsonPath = FindConfigForModel(onnxPath);
            if (jsonPath == null)
                continue;

            string displayName = FormatModelDisplayName(onnxPath);
            results.Add(new LocalVoiceModelOption(onnxPath, jsonPath, displayName));
        }

        return results;
    }

    public static string? FindConfigForModel(string onnxPath)
    {
        string directJson = onnxPath + ".json";
        if (File.Exists(directJson))
            return directJson;

        string dir = Path.GetDirectoryName(onnxPath)!;
        string stem = Path.GetFileNameWithoutExtension(onnxPath);

        string? matchingJson = Directory
            .GetFiles(dir, "*.json", SearchOption.TopDirectoryOnly)
            .FirstOrDefault(f =>
                !f.EndsWith(".bak", StringComparison.OrdinalIgnoreCase) &&
                Path.GetFileName(f).StartsWith(stem, StringComparison.OrdinalIgnoreCase));

        return matchingJson;
    }

    private static string FormatModelDisplayName(string onnxPath)
    {
        string stem = Path.GetFileNameWithoutExtension(onnxPath);
        string[] dashParts = stem.Split('-', 3);
        if (dashParts.Length == 3)
        {
            string locale = dashParts[0];
            string speaker = dashParts[1].Replace('_', ' ');
            string quality = dashParts[2];
            return $"{speaker} ({locale} · {quality})";
        }

        return stem;
    }
}

internal sealed class VoicePickerDialog : Form
{
    private readonly ComboBox _voiceCombo = new() { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill };

    public LocalVoiceModelOption? SelectedModel { get; private set; }

    public VoicePickerDialog(List<LocalVoiceModelOption> models, string? currentOnnxPath)
    {
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        Text = "Select Voice Model";
        ClientSize = new Size(450, 180);
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        BackColor = UiTheme.WindowBg;
        ForeColor = UiTheme.TextPrimary;

        UiTheme.StyleCombo(_voiceCombo);

        foreach (var model in models)
            _voiceCombo.Items.Add(model);

        if (_voiceCombo.Items.Count > 0)
        {
            int matchIndex = !string.IsNullOrEmpty(currentOnnxPath)
                ? models.FindIndex(m => string.Equals(m.OnnxPath, currentOnnxPath, StringComparison.OrdinalIgnoreCase))
                : 0;
            _voiceCombo.SelectedIndex = matchIndex >= 0 ? matchIndex : 0;
        }
        else
        {
            _voiceCombo.Items.Add("No local .onnx models found (SAPI fallback)");
            _voiceCombo.SelectedIndex = 0;
        }

        var card = UiTheme.MakeCard(new Padding(18));
        card.Dock = DockStyle.Fill;

        var label = new Label
        {
            Text = "Installed Piper Voice Model",
            Dock = DockStyle.Top,
            Height = 28,
            TextAlign = ContentAlignment.MiddleLeft,
            Font = UiTheme.FontBodyBold
        };

        var applyBtn = UiTheme.MakeButton("Apply Voice", UiTheme.AccentPrimary, Color.White);
        applyBtn.Width = 114;
        applyBtn.Height = 34;
        applyBtn.Click += (_, _) =>
        {
            SelectedModel = _voiceCombo.SelectedItem as LocalVoiceModelOption;
            DialogResult = DialogResult.OK;
            Close();
        };

        var cancelBtn = UiTheme.MakeButton("Cancel", UiTheme.CardElevated, UiTheme.TextPrimary);
        cancelBtn.Width = 92;
        cancelBtn.Height = 34;
        cancelBtn.DialogResult = DialogResult.Cancel;
        cancelBtn.Click += (_, _) =>
        {
            DialogResult = DialogResult.Cancel;
            Close();
        };

        AcceptButton = applyBtn;
        CancelButton = cancelBtn;

        var btnPanel = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            Height = 42,
            FlowDirection = FlowDirection.RightToLeft,
            Padding = new Padding(0, 6, 0, 0)
        };
        btnPanel.Controls.Add(applyBtn);
        btnPanel.Controls.Add(cancelBtn);

        var mid = new Panel { Dock = DockStyle.Fill, Padding = new Padding(0, 8, 0, 8) };
        mid.Controls.Add(_voiceCombo);

        card.Controls.Add(mid);
        card.Controls.Add(label);
        card.Controls.Add(btnPanel);

        var outer = new Panel { Dock = DockStyle.Fill, Padding = new Padding(12) };
        outer.Controls.Add(card);
        Controls.Add(outer);
    }
}

internal static class WinAudioDevices
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    public struct WAVEINCAPS
    {
        public ushort wMid;
        public ushort wPid;
        public uint vDriverVersion;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string szPname;
        public uint dwFormats;
        public ushort wChannels;
        public ushort wReserved1;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    public struct WAVEOUTCAPS
    {
        public ushort wMid;
        public ushort wPid;
        public uint vDriverVersion;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string szPname;
        public uint dwFormats;
        public ushort wChannels;
        public ushort wReserved1;
        public uint dwSupport;
    }

    [DllImport("winmm.dll")]
    private static extern uint waveInGetNumDevs();

    [DllImport("winmm.dll", CharSet = CharSet.Auto)]
    private static extern uint waveInGetDevCaps(uint uDeviceID, ref WAVEINCAPS pwic, uint cbwic);

    [DllImport("winmm.dll")]
    private static extern uint waveOutGetNumDevs();

    [DllImport("winmm.dll", CharSet = CharSet.Auto)]
    private static extern uint waveOutGetDevCaps(uint uDeviceID, ref WAVEOUTCAPS pwoc, uint cbwoc);

    public static List<AudioDeviceOption> GetInputDevices()
    {
        var list = new List<AudioDeviceOption>();
        uint count = waveInGetNumDevs();
        for (uint i = 0; i < count; i++)
        {
            var caps = new WAVEINCAPS();
            if (waveInGetDevCaps(i, ref caps, (uint)Marshal.SizeOf<WAVEINCAPS>()) == 0)
                list.Add(new AudioDeviceOption((int)i, caps.szPname));
        }
        return list;
    }

    public static List<AudioDeviceOption> GetOutputDevices()
    {
        var list = new List<AudioDeviceOption>
        {
            new AudioDeviceOption(-1, "Windows Default Playback Device")
        };
        uint count = waveOutGetNumDevs();
        for (uint i = 0; i < count; i++)
        {
            var caps = new WAVEOUTCAPS();
            if (waveOutGetDevCaps(i, ref caps, (uint)Marshal.SizeOf<WAVEOUTCAPS>()) == 0)
                list.Add(new AudioDeviceOption((int)i, caps.szPname));
        }
        return list;
    }
}

public class DeviceSelectorForm : Form
{
    public Screen? SelectedScreen { get; private set; }
    public int SelectedMicDeviceId { get; private set; }
    public int SelectedSpeakerDeviceId { get; private set; }
    public string? SelectedVoiceModelPath { get; private set; }
    public PttInputBinding? SelectedPttBinding { get; private set; }
    public AppSettings UpdatedSettings { get; private set; }

    private readonly ComboBox _screenBox = new() { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill };
    private readonly ComboBox _micBox = new() { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill };
    private readonly ComboBox _speakerBox = new() { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill };
    private readonly ComboBox _voiceBox = new() { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill };
    private readonly ComboBox _pttBox = new() { DropDownStyle = ComboBoxStyle.DropDownList, Dock = DockStyle.Fill };
    private readonly Button _capturePttBtn;
    private readonly Button _apiKeyBtn;
    private readonly Label _apiKeyStatusLabel = new();

    private bool _isCapturingPtt;
    private DateTime _captureArmedUtc;

    public DeviceSelectorForm(AppSettings initialSettings)
    {
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        UpdatedSettings = initialSettings;

        Text = $"{AppInfo.NameAndVersion} · Session Setup";
        ClientSize = new Size(580, 710);
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        KeyPreview = true;
        BackColor = UiTheme.WindowBg;
        ForeColor = UiTheme.TextPrimary;

        UiTheme.StyleCombo(_screenBox);
        UiTheme.StyleCombo(_micBox);
        UiTheme.StyleCombo(_speakerBox);
        UiTheme.StyleCombo(_voiceBox);
        UiTheme.StyleCombo(_pttBox);

        var screens = Screen.AllScreens;
        int screenSelectIdx = 0;
        for (int i = 0; i < screens.Length; i++)
        {
            var s = screens[i];
            string primary = s.Primary ? " [Primary]" : "";
            _screenBox.Items.Add($"Monitor {i + 1}: {s.DeviceName} ({s.Bounds.Width}×{s.Bounds.Height}){primary}");
            if (!string.IsNullOrEmpty(initialSettings.ScreenDeviceName)
                && string.Equals(s.DeviceName, initialSettings.ScreenDeviceName, StringComparison.OrdinalIgnoreCase))
            {
                screenSelectIdx = i;
            }
        }
        if (_screenBox.Items.Count > 0) _screenBox.SelectedIndex = screenSelectIdx;

        var mics = WinAudioDevices.GetInputDevices();
        int micSelectIdx = 0;
        for (int i = 0; i < mics.Count; i++)
        {
            _micBox.Items.Add(mics[i]);
            if (mics[i].DeviceId == initialSettings.MicDeviceId)
                micSelectIdx = i;
        }
        if (_micBox.Items.Count > 0) _micBox.SelectedIndex = micSelectIdx;

        var speakers = WinAudioDevices.GetOutputDevices();
        int speakerSelectIdx = 0;
        for (int i = 0; i < speakers.Count; i++)
        {
            _speakerBox.Items.Add(speakers[i]);
            if (speakers[i].DeviceId == initialSettings.SpeakerDeviceId)
                speakerSelectIdx = i;
        }
        if (_speakerBox.Items.Count > 0) _speakerBox.SelectedIndex = speakerSelectIdx;

        PopulateInstalledVoices(initialSettings.VoiceModelPath);

        foreach (var preset in PttInputCatalog.Presets)
            _pttBox.Items.Add(preset);

        if (initialSettings.PttBinding != null)
        {
            int matchedPreset = -1;
            for (int i = 0; i < _pttBox.Items.Count; i++)
            {
                if (_pttBox.Items[i] is PttInputBinding b && BindingsMatch(b, initialSettings.PttBinding))
                {
                    matchedPreset = i;
                    break;
                }
            }

            if (matchedPreset >= 0)
            {
                _pttBox.SelectedIndex = matchedPreset;
            }
            else
            {
                var normalized = EnsurePollKey(initialSettings.PttBinding);
                _pttBox.SelectedIndex = _pttBox.Items.Add(normalized);
            }
        }
        else if (_pttBox.Items.Count > 0)
        {
            _pttBox.SelectedIndex = 0;
        }

        // Top Header
        var titleHeader = new Panel
        {
            Dock = DockStyle.Top,
            Height = 72,
            Padding = new Padding(20, 14, 20, 6)
        };
        var titleLbl = new Label
        {
            Text = $"{AppInfo.AppName} Setup",
            Dock = DockStyle.Top,
            Height = 28,
            Font = UiTheme.FontTitle,
            ForeColor = UiTheme.TextPrimary
        };
        var subLbl = new Label
        {
            Text = "Configure capture monitor, audio routing, voice model, and push-to-talk.",
            Dock = DockStyle.Fill,
            Font = UiTheme.FontSmall,
            ForeColor = UiTheme.TextSecondary
        };
        titleHeader.Controls.Add(subLbl);
        titleHeader.Controls.Add(titleLbl);

        // Card 1: Hardware Routing
        var hwCard = UiTheme.MakeCard(new Padding(16));
        hwCard.Dock = DockStyle.Top;
        hwCard.Height = 236;

        var hwGrid = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 7
        };
        hwGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        hwGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, 24f));
        hwGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, 24f));
        hwGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, 34f));
        hwGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, 24f));
        hwGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, 34f));
        hwGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, 24f));
        hwGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, 34f));

        hwGrid.Controls.Add(MakeSectionHeader("HARDWARE ROUTING"), 0, 0);
        hwGrid.Controls.Add(MakeFieldLabel("Capture Display"), 0, 1);
        hwGrid.Controls.Add(_screenBox, 0, 2);
        hwGrid.Controls.Add(MakeFieldLabel("Microphone Input"), 0, 3);
        hwGrid.Controls.Add(_micBox, 0, 4);
        hwGrid.Controls.Add(MakeFieldLabel("Speaker / Headset Output"), 0, 5);
        hwGrid.Controls.Add(_speakerBox, 0, 6);
        hwCard.Controls.Add(hwGrid);

        // Card 2: Voice & Controls
        var voiceCard = UiTheme.MakeCard(new Padding(16));
        voiceCard.Dock = DockStyle.Top;
        voiceCard.Height = 178;

        var pttRowPanel = new Panel { Dock = DockStyle.Fill };
        _capturePttBtn = UiTheme.MakeButton("Capture", UiTheme.CardElevated, UiTheme.TextPrimary);
        _capturePttBtn.Dock = DockStyle.Right;
        _capturePttBtn.Width = 104;
        _capturePttBtn.Click += (_, _) => TogglePttCapture();

        pttRowPanel.Controls.Add(_pttBox);
        pttRowPanel.Controls.Add(new Panel { Dock = DockStyle.Right, Width = 10 });
        pttRowPanel.Controls.Add(_capturePttBtn);

        var voiceGrid = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 5
        };
        voiceGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        voiceGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, 24f));
        voiceGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, 24f));
        voiceGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, 34f));
        voiceGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, 24f));
        voiceGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, 34f));

        voiceGrid.Controls.Add(MakeSectionHeader("VOICE & PUSH-TO-TALK"), 0, 0);
        voiceGrid.Controls.Add(MakeFieldLabel("Installed Piper Voice Model"), 0, 1);
        voiceGrid.Controls.Add(_voiceBox, 0, 2);
        voiceGrid.Controls.Add(MakeFieldLabel("Push-to-Talk Binding"), 0, 3);
        voiceGrid.Controls.Add(pttRowPanel, 0, 4);
        voiceCard.Controls.Add(voiceGrid);

        // Card 3: API Key
        var apiCard = UiTheme.MakeCard(new Padding(16));
        apiCard.Dock = DockStyle.Top;
        apiCard.Height = 96;

        var apiRowPanel = new Panel { Dock = DockStyle.Fill };
        _apiKeyBtn = UiTheme.MakeButton("Configure Key", UiTheme.AccentBlue, Color.White);
        _apiKeyBtn.Dock = DockStyle.Right;
        _apiKeyBtn.Width = 140;
        _apiKeyBtn.Click += (_, _) => PromptApiKey();

        _apiKeyStatusLabel.Dock = DockStyle.Fill;
        _apiKeyStatusLabel.TextAlign = ContentAlignment.MiddleLeft;
        _apiKeyStatusLabel.Font = UiTheme.FontSmallBold;
        RefreshApiKeyStatusLabel();

        apiRowPanel.Controls.Add(_apiKeyStatusLabel);
        apiRowPanel.Controls.Add(_apiKeyBtn);

        var apiGrid = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2
        };
        apiGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
        apiGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, 24f));
        apiGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, 34f));
        apiGrid.Controls.Add(MakeSectionHeader("GEMINI API AUTHENTICATION"), 0, 0);
        apiGrid.Controls.Add(apiRowPanel, 0, 1);
        apiCard.Controls.Add(apiGrid);

        // Footer Start Button + Small Version Area
        var footerPanel = new Panel
        {
            Dock = DockStyle.Bottom,
            Height = 84,
            Padding = new Padding(20, 8, 20, 10)
        };

        var versionFooterBar = new Panel
        {
            Dock = DockStyle.Bottom,
            Height = 20
        };
        var versionLabel = new Label
        {
            Text = $"About  ·  {AppInfo.AppName} {AppInfo.Version}",
            Dock = DockStyle.Right,
            AutoSize = true,
            Cursor = Cursors.Hand,
            Font = UiTheme.FontSmall,
            ForeColor = UiTheme.TextMuted
        };
        versionLabel.MouseEnter += (_, _) => versionLabel.ForeColor = UiTheme.AccentPrimarySoft;
        versionLabel.MouseLeave += (_, _) => versionLabel.ForeColor = UiTheme.TextMuted;
        versionLabel.Click += (_, _) =>
        {
            using var about = new AboutDialog();
            about.ShowDialog(this);
        };
        versionFooterBar.Controls.Add(versionLabel);

        var startBtn = UiTheme.MakeButton("Start Session  →", UiTheme.AccentPrimary, Color.White, UiTheme.FontBodyBold);
        startBtn.Dock = DockStyle.Fill;
        startBtn.Click += (_, _) =>
        {
            if (screens.Length == 0
                || _micBox.SelectedItem is not AudioDeviceOption mic
                || _speakerBox.SelectedItem is not AudioDeviceOption spk)
            {
                MessageBox.Show("Select a display, microphone, and playback device.", "Missing Hardware");
                return;
            }

            var chosenScreen = screens[_screenBox.SelectedIndex];
            var chosenVoicePath = (_voiceBox.SelectedItem as LocalVoiceModelOption)?.OnnxPath;
            var chosenPtt = EnsurePollKey(_pttBox.SelectedItem as PttInputBinding ?? PttInputCatalog.DefaultBinding);

            SelectedScreen = chosenScreen;
            SelectedMicDeviceId = mic.DeviceId;
            SelectedSpeakerDeviceId = spk.DeviceId;
            SelectedVoiceModelPath = chosenVoicePath;
            SelectedPttBinding = chosenPtt;

            UpdatedSettings.ScreenDeviceName = chosenScreen.DeviceName;
            UpdatedSettings.MicDeviceId = mic.DeviceId;
            UpdatedSettings.SpeakerDeviceId = spk.DeviceId;
            UpdatedSettings.VoiceModelPath = chosenVoicePath;
            UpdatedSettings.PttBinding = chosenPtt;

            DialogResult = DialogResult.OK;
            Close();
        };

        var startBtnWrap = new Panel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(0, 0, 0, 6)
        };
        startBtnWrap.Controls.Add(startBtn);

        footerPanel.Controls.Add(startBtnWrap);
        footerPanel.Controls.Add(versionFooterBar);

        var cardsStack = new Panel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(20, 6, 20, 6)
        };
        cardsStack.Controls.Add(apiCard);
        cardsStack.Controls.Add(new Panel { Dock = DockStyle.Top, Height = 12 });
        cardsStack.Controls.Add(voiceCard);
        cardsStack.Controls.Add(new Panel { Dock = DockStyle.Top, Height = 12 });
        cardsStack.Controls.Add(hwCard);

        Controls.Add(cardsStack);
        Controls.Add(footerPanel);
        Controls.Add(titleHeader);
    }

    private static PttInputBinding EnsurePollKey(PttInputBinding binding)
    {
        if (binding.PollVirtualKey != 0)
            return binding;

        if (binding.Kind == PttInputKind.Keyboard && binding.VirtualKeyCode != 0)
            return binding with { PollVirtualKey = (int)binding.VirtualKeyCode };

        if (binding.Kind == PttInputKind.MouseButton)
        {
            int vk = binding.MouseDownMessage == PttInputCatalog.WM_MBUTTONDOWN
                ? PttInputCatalog.VK_MBUTTON
                : binding.MouseButtonData == PttInputCatalog.XBUTTON2
                    ? PttInputCatalog.VK_XBUTTON2
                    : PttInputCatalog.VK_XBUTTON1;
            return binding with { PollVirtualKey = vk };
        }

        return PttInputCatalog.DefaultBinding;
    }

    private void PromptApiKey()
    {
        using var dlg = new ApiKeyDialog(UpdatedSettings.ApiKey);
        if (dlg.ShowDialog(this) != DialogResult.OK)
            return;

        UpdatedSettings.ApiKey = string.IsNullOrWhiteSpace(dlg.ApiKeyValue) ? null : dlg.ApiKeyValue;
        AppSettingsStore.Save(UpdatedSettings);
        RefreshApiKeyStatusLabel();
    }

    private void RefreshApiKeyStatusLabel()
    {
        string? key = UpdatedSettings.ApiKey;
        if (!string.IsNullOrWhiteSpace(key))
        {
            string suffix = key.Length >= 4 ? key[^4..] : key;
            _apiKeyStatusLabel.ForeColor = UiTheme.AccentPrimarySoft;
            _apiKeyStatusLabel.Text = $"● Active (••••{suffix})";
        }
        else if (!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("GEMINI_API_KEY")))
        {
            _apiKeyStatusLabel.ForeColor = UiTheme.AccentBlue;
            _apiKeyStatusLabel.Text = "● Using GEMINI_API_KEY environment variable";
        }
        else
        {
            _apiKeyStatusLabel.ForeColor = UiTheme.AccentAmber;
            _apiKeyStatusLabel.Text = "● Not configured";
        }
    }

    private static bool BindingsMatch(PttInputBinding a, PttInputBinding b) =>
        a.Kind == PttInputKind.Keyboard
            ? b.Kind == PttInputKind.Keyboard && a.VirtualKeyCode == b.VirtualKeyCode
            : b.Kind == PttInputKind.MouseButton
              && a.MouseDownMessage == b.MouseDownMessage
              && a.MouseButtonData == b.MouseButtonData;

    private void TogglePttCapture()
    {
        if (!_isCapturingPtt)
        {
            _isCapturingPtt = true;
            _captureArmedUtc = DateTime.UtcNow;
            _capturePttBtn.Text = "Press...";
            _capturePttBtn.BackColor = UiTheme.AccentPrimary;
            _pttBox.Enabled = false;
            Focus();
        }
        else
        {
            StopPttCapture();
        }
    }

    private void StopPttCapture()
    {
        _isCapturingPtt = false;
        _capturePttBtn.Text = "Capture";
        _capturePttBtn.BackColor = UiTheme.CardElevated;
        _pttBox.Enabled = true;
    }

    private void ApplyCapturedBinding(PttInputBinding binding)
    {
        int existingIdx = -1;
        for (int i = 0; i < _pttBox.Items.Count; i++)
        {
            if (_pttBox.Items[i] is PttInputBinding item && BindingsMatch(item, binding))
            {
                existingIdx = i;
                break;
            }
        }

        if (existingIdx >= 0)
        {
            _pttBox.SelectedIndex = existingIdx;
        }
        else
        {
            int idx = _pttBox.Items.Add(binding);
            _pttBox.SelectedIndex = idx;
        }

        StopPttCapture();
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (_isCapturingPtt && (DateTime.UtcNow - _captureArmedUtc).TotalMilliseconds > 80)
        {
            Keys keyCode = keyData & Keys.KeyCode;
            if (keyCode == Keys.Escape)
            {
                StopPttCapture();
                return true;
            }

            if (keyCode != Keys.None)
            {
                ApplyCapturedBinding(PttInputCatalog.FromKey(keyData));
                return true;
            }
        }

        return base.ProcessCmdKey(ref msg, keyData);
    }

    protected override void WndProc(ref Message m)
    {
        if (_isCapturingPtt && (DateTime.UtcNow - _captureArmedUtc).TotalMilliseconds > 80)
        {
            if (m.Msg == PttInputCatalog.WM_MBUTTONDOWN)
            {
                ApplyCapturedBinding(PttInputCatalog.FromMouseButton(
                    PttInputCatalog.WM_MBUTTONDOWN,
                    PttInputCatalog.WM_MBUTTONUP,
                    0,
                    PttInputCatalog.VK_MBUTTON,
                    "Middle Mouse Button (MMB)"));
                return;
            }

            if (m.Msg == PttInputCatalog.WM_XBUTTONDOWN)
            {
                uint xButton = (uint)((m.WParam.ToInt64() >> 16) & 0xFFFF);
                var binding = xButton == PttInputCatalog.XBUTTON2
                    ? PttInputCatalog.FromMouseButton(
                        PttInputCatalog.WM_XBUTTONDOWN,
                        PttInputCatalog.WM_XBUTTONUP,
                        PttInputCatalog.XBUTTON2,
                        PttInputCatalog.VK_XBUTTON2,
                        "Mouse Button 5 (Forward / X2)")
                    : PttInputCatalog.FromMouseButton(
                        PttInputCatalog.WM_XBUTTONDOWN,
                        PttInputCatalog.WM_XBUTTONUP,
                        PttInputCatalog.XBUTTON1,
                        PttInputCatalog.VK_XBUTTON1,
                        "Mouse Button 4 (Back / X1)");
                ApplyCapturedBinding(binding);
                return;
            }
        }

        base.WndProc(ref m);
    }

    private void PopulateInstalledVoices(string? preferredPath)
    {
        var installedModels = PiperLocalScanner.DiscoverModels(AppContext.BaseDirectory);
        foreach (var model in installedModels)
            _voiceBox.Items.Add(model);

        if (_voiceBox.Items.Count > 0)
        {
            int idx = 0;
            if (!string.IsNullOrWhiteSpace(preferredPath))
            {
                int found = installedModels.FindIndex(m =>
                    string.Equals(m.OnnxPath, preferredPath, StringComparison.OrdinalIgnoreCase));
                if (found >= 0) idx = found;
            }
            _voiceBox.SelectedIndex = idx;
        }
        else
        {
            _voiceBox.Items.Add("No local .onnx models found (SAPI fallback)");
            _voiceBox.SelectedIndex = 0;
        }
    }

    private static Label MakeSectionHeader(string text) => new()
    {
        Text = text,
        Dock = DockStyle.Fill,
        TextAlign = ContentAlignment.MiddleLeft,
        Font = UiTheme.FontSection,
        ForeColor = UiTheme.AccentPrimarySoft
    };

    private static Label MakeFieldLabel(string text) => new()
    {
        Text = text,
        Dock = DockStyle.Fill,
        TextAlign = ContentAlignment.BottomLeft,
        Font = UiTheme.FontSmallBold,
        ForeColor = UiTheme.TextSecondary
    };
}

internal sealed class SelectedMicRecorder : IDisposable
{
    private const uint CALLBACK_NULL = 0;
    private const uint WHDR_DONE = 0x00000001;
    private const int SampleRate = 16000;
    private const short BitsPerSample = 16;
    private const short Channels = 1;

    [StructLayout(LayoutKind.Sequential)]
    private struct WAVEFORMATEX
    {
        public ushort wFormatTag;
        public ushort nChannels;
        public uint nSamplesPerSec;
        public uint nAvgBytesPerSec;
        public ushort nBlockAlign;
        public ushort wBitsPerSample;
        public ushort cbSize;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WAVEHDR
    {
        public IntPtr lpData;
        public uint dwBufferLength;
        public uint dwBytesRecorded;
        public IntPtr dwUser;
        public uint dwFlags;
        public uint dwLoops;
        public IntPtr lpNext;
        public IntPtr reserved;
    }

    [DllImport("winmm.dll")]
    private static extern uint waveInOpen(out IntPtr phwi, uint uDeviceID, ref WAVEFORMATEX pwfx, IntPtr dwCallback, IntPtr dwInstance, uint fdwOpen);

    [DllImport("winmm.dll")]
    private static extern uint waveInPrepareHeader(IntPtr hwi, IntPtr pwh, uint cbwh);

    [DllImport("winmm.dll")]
    private static extern uint waveInUnprepareHeader(IntPtr hwi, IntPtr pwh, uint cbwh);

    [DllImport("winmm.dll")]
    private static extern uint waveInAddBuffer(IntPtr hwi, IntPtr pwh, uint cbwh);

    [DllImport("winmm.dll")]
    private static extern uint waveInStart(IntPtr hwi);

    [DllImport("winmm.dll")]
    private static extern uint waveInStop(IntPtr hwi);

    [DllImport("winmm.dll")]
    private static extern uint waveInReset(IntPtr hwi);

    [DllImport("winmm.dll")]
    private static extern uint waveInClose(IntPtr hwi);

    private readonly int _deviceId;
    private readonly List<BufferSlot> _slots = new();
    private readonly MemoryStream _pcmStream = new();
    private IntPtr _hWaveIn = IntPtr.Zero;
    private bool _recording;
    private float _currentLevel01;

    private sealed class BufferSlot
    {
        public byte[] Data = Array.Empty<byte>();
        public GCHandle DataPin;
        public IntPtr HeaderPtr = IntPtr.Zero;
        public int BufferBytes;
    }

    public float CurrentLevel01 => Volatile.Read(ref _currentLevel01);

    public SelectedMicRecorder(int deviceId)
    {
        _deviceId = deviceId;
    }

    public void Start()
    {
        if (_recording) return;
        _pcmStream.SetLength(0);
        _slots.Clear();

        var fmt = new WAVEFORMATEX
        {
            wFormatTag = 1,
            nChannels = (ushort)Channels,
            nSamplesPerSec = SampleRate,
            nAvgBytesPerSec = SampleRate * Channels * (BitsPerSample / 8),
            nBlockAlign = (ushort)(Channels * (BitsPerSample / 8)),
            wBitsPerSample = (ushort)BitsPerSample,
            cbSize = 0
        };

        uint openRes = waveInOpen(out _hWaveIn, (uint)_deviceId, ref fmt, IntPtr.Zero, IntPtr.Zero, CALLBACK_NULL);
        if (openRes != 0 || _hWaveIn == IntPtr.Zero)
            throw new InvalidOperationException($"Failed to open microphone device {_deviceId} (code {openRes}).");

        int hdrSize = Marshal.SizeOf<WAVEHDR>();
        int bufferBytes = SampleRate * (BitsPerSample / 8) / 10;

        for (int i = 0; i < 10; i++)
        {
            var slot = new BufferSlot
            {
                Data = new byte[bufferBytes],
                BufferBytes = bufferBytes
            };
            slot.DataPin = GCHandle.Alloc(slot.Data, GCHandleType.Pinned);
            slot.HeaderPtr = Marshal.AllocHGlobal(hdrSize);

            var hdr = new WAVEHDR
            {
                lpData = slot.DataPin.AddrOfPinnedObject(),
                dwBufferLength = (uint)bufferBytes
            };
            Marshal.StructureToPtr(hdr, slot.HeaderPtr, false);

            waveInPrepareHeader(_hWaveIn, slot.HeaderPtr, (uint)hdrSize);
            waveInAddBuffer(_hWaveIn, slot.HeaderPtr, (uint)hdrSize);
            _slots.Add(slot);
        }

        _recording = true;
        uint startRes = waveInStart(_hWaveIn);
        if (startRes != 0)
        {
            StopAndBuildWav();
            throw new InvalidOperationException($"Failed to start recording on device {_deviceId} (code {startRes}).");
        }
    }

    public void PollBuffers()
    {
        if (!_recording || _hWaveIn == IntPtr.Zero) return;

        int hdrSize = Marshal.SizeOf<WAVEHDR>();
        foreach (var slot in _slots)
        {
            if (slot.HeaderPtr == IntPtr.Zero) continue;

            var hdr = Marshal.PtrToStructure<WAVEHDR>(slot.HeaderPtr);
            if ((hdr.dwFlags & WHDR_DONE) != 0 && hdr.dwBytesRecorded > 0)
            {
                int recorded = Math.Min((int)hdr.dwBytesRecorded, slot.BufferBytes);
                _pcmStream.Write(slot.Data, 0, recorded);
                UpdateLevel(slot.Data, recorded);

                waveInUnprepareHeader(_hWaveIn, slot.HeaderPtr, (uint)hdrSize);

                hdr.dwBytesRecorded = 0;
                hdr.dwFlags = 0;
                Marshal.StructureToPtr(hdr, slot.HeaderPtr, false);

                waveInPrepareHeader(_hWaveIn, slot.HeaderPtr, (uint)hdrSize);
                waveInAddBuffer(_hWaveIn, slot.HeaderPtr, (uint)hdrSize);
            }
        }
    }

    private void UpdateLevel(byte[] buffer, int bytesCount)
    {
        int maxSample = 0;
        for (int i = 0; i + 1 < bytesCount; i += 2)
        {
            short sample = BitConverter.ToInt16(buffer, i);
            int abs = Math.Abs((int)sample);
            if (abs > maxSample) maxSample = abs;
        }
        float norm = Math.Clamp(maxSample / 32768f, 0f, 1f);
        Volatile.Write(ref _currentLevel01, norm);
    }

    public byte[] StopAndBuildWav()
    {
        if (!_recording) return Array.Empty<byte>();
        _recording = false;

        int hdrSize = Marshal.SizeOf<WAVEHDR>();
        if (_hWaveIn != IntPtr.Zero)
        {
            waveInStop(_hWaveIn);
            waveInReset(_hWaveIn);

            foreach (var slot in _slots)
            {
                if (slot.HeaderPtr != IntPtr.Zero)
                {
                    var hdr = Marshal.PtrToStructure<WAVEHDR>(slot.HeaderPtr);
                    if (hdr.dwBytesRecorded > 0)
                    {
                        int recorded = Math.Min((int)hdr.dwBytesRecorded, slot.BufferBytes);
                        _pcmStream.Write(slot.Data, 0, recorded);
                    }

                    waveInUnprepareHeader(_hWaveIn, slot.HeaderPtr, (uint)hdrSize);
                    Marshal.FreeHGlobal(slot.HeaderPtr);
                    slot.HeaderPtr = IntPtr.Zero;
                }

                if (slot.DataPin.IsAllocated)
                    slot.DataPin.Free();
            }

            waveInClose(_hWaveIn);
            _hWaveIn = IntPtr.Zero;
        }

        _slots.Clear();
        Volatile.Write(ref _currentLevel01, 0f);

        byte[] pcm = _pcmStream.ToArray();
        if (pcm.Length == 0)
            pcm = new byte[SampleRate * (BitsPerSample / 8) / 4];

        return WrapPcmInWav(pcm, SampleRate, Channels, BitsPerSample);
    }

    private static byte[] WrapPcmInWav(byte[] pcmData, int sampleRate, short channels, short bitsPerSample)
    {
        int byteRate = sampleRate * channels * (bitsPerSample / 8);
        short blockAlign = (short)(channels * (bitsPerSample / 8));

        using var ms = new MemoryStream(44 + pcmData.Length);
        using var bw = new BinaryWriter(ms);

        bw.Write(Encoding.ASCII.GetBytes("RIFF"));
        bw.Write(36 + pcmData.Length);
        bw.Write(Encoding.ASCII.GetBytes("WAVE"));
        bw.Write(Encoding.ASCII.GetBytes("fmt "));
        bw.Write(16);
        bw.Write((short)1);
        bw.Write(channels);
        bw.Write(sampleRate);
        bw.Write(byteRate);
        bw.Write(blockAlign);
        bw.Write(bitsPerSample);
        bw.Write(Encoding.ASCII.GetBytes("data"));
        bw.Write(pcmData.Length);
        bw.Write(pcmData);
        bw.Flush();

        return ms.ToArray();
    }

    public void Dispose()
    {
        if (_recording)
            StopAndBuildWav();
        _pcmStream.Dispose();
    }
}

internal sealed class SelectedSpeakerPlayer : IDisposable
{
    private readonly int _deviceId;
    private CancellationTokenSource? _playCts;
    private float _volume01 = 0.60f;
    private static readonly byte[] _tickOpenWav = BuildMicroTickWav(isOpen: true);
    private static readonly byte[] _tickCloseWav = BuildMicroTickWav(isOpen: false);

    public SelectedSpeakerPlayer(int deviceId)
    {
        _deviceId = deviceId;
    }

    public void SetVolumePercent(int percent)
    {
        float clamped = Math.Clamp(percent / 100f, 0f, 1f);
        Volatile.Write(ref _volume01, clamped);
    }

    public void PlayRadioTick(bool micOpened)
    {
        float gain = Volatile.Read(ref _volume01) * 0.45f; // subtle, non-intrusive level
        if (gain <= 0.005f)
            return;

        byte[] baseWav = micOpened ? _tickOpenWav : _tickCloseWav;
        byte[] scaledWav = ApplyGainTo16BitPcmWav(baseWav, gain);

        _ = Task.Run(() =>
        {
            TryPlayWithWaveOut(scaledWav, _deviceId, CancellationToken.None);
        });
    }

    private static byte[] BuildMicroTickWav(bool isOpen)
    {
        const int sampleRate = 24000;
        const int durationMs = 22;
        int sampleCount = sampleRate * durationMs / 1000;
        byte[] pcm = new byte[sampleCount * 2];

        double freq = isOpen ? 1050.0 : 780.0;
        for (int i = 0; i < sampleCount; i++)
        {
            double t = (double)i / sampleRate;
            double env = Math.Exp(-t * 160.0); // crisp percussive click decay
            double val = Math.Sin(2.0 * Math.PI * freq * t) * env * 14000.0;
            short s = (short)Math.Clamp(val, short.MinValue, short.MaxValue);
            pcm[i * 2] = (byte)(s & 0xFF);
            pcm[i * 2 + 1] = (byte)((s >> 8) & 0xFF);
        }

        using var ms = new MemoryStream(44 + pcm.Length);
        using var bw = new BinaryWriter(ms);
        bw.Write(Encoding.ASCII.GetBytes("RIFF"));
        bw.Write(36 + pcm.Length);
        bw.Write(Encoding.ASCII.GetBytes("WAVE"));
        bw.Write(Encoding.ASCII.GetBytes("fmt "));
        bw.Write(16);
        bw.Write((short)1);
        bw.Write((short)1);
        bw.Write(sampleRate);
        bw.Write(sampleRate * 2);
        bw.Write((short)2);
        bw.Write((short)16);
        bw.Write(Encoding.ASCII.GetBytes("data"));
        bw.Write(pcm.Length);
        bw.Write(pcm);
        bw.Flush();
        return ms.ToArray();
    }

    private static byte[] ApplyGainTo16BitPcmWav(byte[] wavBytes, float gain)
    {
        if (Math.Abs(gain - 1f) < 0.001f || wavBytes.Length <= 44)
            return wavBytes;

        byte[] copy = (byte[])wavBytes.Clone();
        for (int i = 44; i + 1 < copy.Length; i += 2)
        {
            short sample = BitConverter.ToInt16(copy, i);
            int scaled = (int)Math.Round(sample * gain);
            short clampedSample = (short)Math.Clamp(scaled, short.MinValue, short.MaxValue);
            byte[] bytes = BitConverter.GetBytes(clampedSample);
            copy[i] = bytes[0];
            copy[i + 1] = bytes[1];
        }

        return copy;
    }

    public async Task<string> PlayWavAsync(byte[] wavBytes)
    {
        if (wavBytes.Length <= 44)
            return $"Empty WAV buffer ({wavBytes.Length} bytes)";

        _playCts?.Cancel();
        var cts = new CancellationTokenSource();
        _playCts = cts;
        float gain = Volatile.Read(ref _volume01);

        try
        {
            return await Task.Run(() =>
            {
                using var ms = new MemoryStream(wavBytes);
                using var reader = new WaveFileReader(ms);

                if (reader.Length == 0 || reader.TotalTime.TotalMilliseconds < 50)
                    return $"WAV too short ({wavBytes.Length} bytes, {reader.TotalTime.TotalMilliseconds:0}ms, {reader.WaveFormat})";

                var pcmFormat = new WaveFormat(reader.WaveFormat.SampleRate, 16, reader.WaveFormat.Channels);
                using var conversionStream = new WaveFormatConversionStream(pcmFormat, reader);
                using var normalizedWavStream = new MemoryStream();
                WaveFileWriter.WriteWavFileToStream(normalizedWavStream, conversionStream);

                byte[] scaledWav = ApplyGainTo16BitPcmWav(normalizedWavStream.ToArray(), gain);

                if (TryPlayWithWaveOut(scaledWav, _deviceId, cts.Token))
                {
                    return $"OK (dev={_deviceId}, {scaledWav.Length}B, {reader.TotalTime.TotalSeconds:0.1}s, {reader.WaveFormat.SampleRate}Hz, vol={(int)Math.Round(gain * 100)}%)";
                }

                using var playStream = new MemoryStream(scaledWav);
                using var player = new SoundPlayer(playStream);
                player.Load();
                player.PlaySync();

                return $"OK (default fallback, {scaledWav.Length}B, {reader.TotalTime.TotalSeconds:0.1}s)";
            }, cts.Token);
        }
        catch (OperationCanceledException)
        {
            return "Playback canceled";
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Audio playback error: {ex}");
            return $"Playback error: {ex.Message}";
        }
    }

    private static bool TryPlayWithWaveOut(byte[] wavBytes, int deviceId, CancellationToken token)
    {
        try
        {
            using var ms = new MemoryStream(wavBytes);
            using var reader = new WaveFileReader(ms);
            using var waveOut = new WaveOut
            {
                DeviceNumber = deviceId
            };

            var done = new ManualResetEventSlim(false);
            waveOut.PlaybackStopped += (_, _) => done.Set();

            waveOut.Init(reader);
            waveOut.Play();

            while (!done.IsSet)
            {
                if (token.IsCancellationRequested)
                {
                    waveOut.Stop();
                    return true;
                }
                done.Wait(50);
            }

            return true;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"WaveOut failed on device {deviceId}, falling back: {ex}");
            return false;
        }
    }

    public void Dispose()
    {
        _playCts?.Cancel();
    }
}

public class CommsWindowForm : Form
{
    private const int MaxHistoryTurns = 6;
    private const string ModelId = "gemini-3.5-flash-lite";
    private const string ArenaBreakoutGameId = "arena_breakout_infinite";

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int vKey);

    private static readonly MapDefinition[] Maps =
    {
        new("Farm", ["farm.jpg", "farm.jpeg", "farm.png"]),
        new("Valley", ["valley.jpg", "valley.jpeg", "valley.png"]),
        new("Armory", ["armory.jpg", "armory.jpeg", "armory.png"]),
        new("Airport", ["airport.jpg", "airport.jpeg", "airport.png"]),
        new("TV Station", ["tv_station.jpg", "tv station.jpg", "tvstation.jpg", "tv_station.jpeg", "tv station.jpeg", "tvstation.jpeg", "tv_station.png"]),
        new("Northridge", ["northridge.jpg", "northridge.jpeg", "northridge.png"]),
        new("Bay", ["bay.jpg", "bay.jpeg", "bay.png"]),
        new("Lab 76", ["lab_76.jpg", "lab 76.jpg", "lab76.jpg", "lab_76.jpeg", "lab 76.jpeg", "lab76.jpeg", "lab_76.png"])
    };

    public bool ReturnToSetupRequested { get; private set; }

    private readonly SessionConfig _config;
    private readonly AppSettings _settings;
    private readonly PttInputBinding _ptt;
    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(25) };
    private readonly SelectedMicRecorder _micRecorder;
    private readonly SelectedSpeakerPlayer _speakerPlayer;
    private readonly System.Windows.Forms.Timer _pollTimer = new() { Interval = 30 };
    private readonly System.Windows.Forms.Timer _listenUiTimer = new() { Interval = 80 };
    private readonly string _mapsFolderPath;
    private readonly Screen _secondaryScreen;

    private readonly NotifyIcon _trayIcon;
    private readonly ContextMenuStrip _trayMenu;
    private readonly Icon _idleIcon;
    private readonly Icon _activeIcon;

    private readonly List<RaidTurn> _raidHistory = new();
    private int _raidNumber = 1;
    private int _calloutCount;

    private bool _isGameMode;
    private GameProfile _activeGameProfile;

    private readonly Label _statusLabel = new();
    private readonly Panel _listenBanner = new();
    private readonly Label _listenLabel = new();
    private readonly ProgressBar _micLevelBar = new();
    private readonly ProgressBar _downloadProgressBar = new();
    private readonly RichTextBox _outputBox = new();
    private readonly Button _backBtn;
    private readonly Button _modeToggleBtn;
    private readonly ComboBox _gameProfileCombo = new() { DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly Button _newRaidBtn;
    private readonly Button _voiceBtn;
    private readonly Button _apiKeyBtn;
    private readonly Button _trayMinBtn;
    private readonly TrackBar _volumeSlider = new();
    private readonly Label _volumeLabel = new();
    private readonly Panel _mapsCard;
    private readonly Panel _mapsSpacer;

    private string? _piperExePath;
    private string? _piperWorkingDir;
    private string? _piperOnnxPath;
    private string? _piperConfigJsonPath;

    private bool _pttKeyWasDown;
    private long _lastTriggerTicks;

    private DateTime _recordStartUtc;
    private bool _pulseBright;
    private bool _isRecording;
    private bool _isBusy;
    private bool _exitingFromTray;
    private string? _capturedBase64Image;

    public CommsWindowForm(SessionConfig config)
    {
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        _config = config;
        _settings = config.Settings;
        _ptt = config.PttBinding;

        _isGameMode = _settings.GameMode;
        _activeGameProfile = GameProfileCatalog.GetByIdOrDefault(_settings.SelectedGameId);
        _settings.GameMode = _isGameMode;
        _settings.SelectedGameId = _activeGameProfile.Id;

        _micRecorder = new SelectedMicRecorder(_config.MicDeviceId);
        _speakerPlayer = new SelectedSpeakerPlayer(_config.SpeakerDeviceId);
        _mapsFolderPath = Path.Combine(AppContext.BaseDirectory, "maps");
        Directory.CreateDirectory(_mapsFolderPath);

        _secondaryScreen = Screen.AllScreens.FirstOrDefault(s => s.DeviceName != _config.TargetScreen.DeviceName)
            ?? _config.TargetScreen;

        _idleIcon = UiTheme.CreateTrayIcon(UiTheme.AccentPrimary);
        _activeIcon = UiTheme.CreateTrayIcon(UiTheme.AccentAmber);

        Text = AppInfo.NameAndVersion;
        Icon = _idleIcon;
        Size = new Size(920, 680);
        MinimumSize = new Size(780, 540);
        BackColor = UiTheme.WindowBg;
        ForeColor = UiTheme.TextPrimary;
        KeyPreview = true;

        StartPosition = FormStartPosition.Manual;
        Location = new Point(
            _secondaryScreen.WorkingArea.Left + 24,
            _secondaryScreen.WorkingArea.Top + 24
        );

        // System Tray
        _trayMenu = new ContextMenuStrip
        {
            BackColor = UiTheme.CardBg,
            ForeColor = UiTheme.TextPrimary,
            Font = UiTheme.FontSmall
        };
        _trayMenu.Items.Add("Restore Window", null, (_, _) => RestoreFromTray());
        _trayMenu.Items.Add("Hardware Setup...", null, (_, _) => { RestoreFromTray(); ReturnToSetup(); });
        _trayMenu.Items.Add("New Session", null, (_, _) => ResetRaidSession());
        _trayMenu.Items.Add(new ToolStripSeparator());
        _trayMenu.Items.Add("Exit", null, (_, _) => ExitApplication());

        _trayIcon = new NotifyIcon
        {
            Icon = _idleIcon,
            Text = $"{AppInfo.NameAndVersion} — Ready",
            ContextMenuStrip = _trayMenu,
            Visible = true
        };
        _trayIcon.DoubleClick += (_, _) => RestoreFromTray();
        _trayIcon.MouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left)
                RestoreFromTray();
        };

        // Two-Row Top Toolbar
        var headerContainer = new Panel
        {
            Dock = DockStyle.Top,
            Height = 94,
            BackColor = UiTheme.CardBg,
            Padding = new Padding(14, 8, 14, 8)
        };
        headerContainer.Paint += (_, e) =>
        {
            using var pen = new Pen(UiTheme.BorderSubtle, 1);
            e.Graphics.DrawLine(pen, 0, headerContainer.Height - 1, headerContainer.Width, headerContainer.Height - 1);
        };

        // Row 1: Navigation, PTT pill, Mode toggle, and wide Game Profile Dropdown
        var topToolbarRow = new Panel
        {
            Dock = DockStyle.Top,
            Height = 36
        };

        _backBtn = UiTheme.MakeButton("← Setup", UiTheme.CardElevated, UiTheme.TextPrimary, UiTheme.FontSmallBold, UiTheme.BorderAccent);
        _backBtn.Dock = DockStyle.Left;
        _backBtn.Width = 90;
        _backBtn.Click += (_, _) => ReturnToSetup();

        var pttPill = new Label
        {
            Text = $"PTT · {_ptt.Label}",
            Dock = DockStyle.Left,
            AutoSize = false,
            Width = 175,
            TextAlign = ContentAlignment.MiddleCenter,
            BackColor = UiTheme.InputBg,
            ForeColor = UiTheme.AccentPrimarySoft,
            Font = UiTheme.FontSmallBold
        };

        _modeToggleBtn = UiTheme.MakeButton(
            string.Empty,
            UiTheme.AccentPrimary,
            Color.White,
            UiTheme.FontSmallBold,
            UiTheme.BorderAccent);
        _modeToggleBtn.Dock = DockStyle.Left;
        _modeToggleBtn.Width = 132;
        _modeToggleBtn.Click += (_, _) => ToggleAssistantMode();

        UiTheme.StyleCombo(_gameProfileCombo);
        _gameProfileCombo.Dock = DockStyle.Fill;
        _gameProfileCombo.DropDownHeight = 280;
        _gameProfileCombo.DropDownWidth = 360;
        foreach (var profile in GameProfileCatalog.Profiles)
            _gameProfileCombo.Items.Add(profile);

        int selectedProfileIdx = 0;
        for (int i = 0; i < GameProfileCatalog.Profiles.Count; i++)
        {
            if (string.Equals(GameProfileCatalog.Profiles[i].Id, _activeGameProfile.Id, StringComparison.OrdinalIgnoreCase))
            {
                selectedProfileIdx = i;
                break;
            }
        }
        if (_gameProfileCombo.Items.Count > 0)
            _gameProfileCombo.SelectedIndex = selectedProfileIdx;

        _gameProfileCombo.SelectedIndexChanged += (_, _) =>
        {
            if (_gameProfileCombo.SelectedItem is GameProfile profile)
            {
                _activeGameProfile = profile;
                _settings.SelectedGameId = profile.Id;
                AppSettingsStore.Save(_settings);
                UpdateMapsVisibility();

                if (_isGameMode && !_isRecording && !_isBusy)
                    _statusLabel.Text = GetStandbyStatusText();
            }
        };

        var gameComboWrap = new Panel
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(0, 4, 0, 0)
        };
        gameComboWrap.Controls.Add(_gameProfileCombo);

        topToolbarRow.Controls.Add(gameComboWrap);
        topToolbarRow.Controls.Add(new Panel { Dock = DockStyle.Left, Width = 8 });
        topToolbarRow.Controls.Add(_modeToggleBtn);
        topToolbarRow.Controls.Add(new Panel { Dock = DockStyle.Left, Width = 8 });
        topToolbarRow.Controls.Add(pttPill);
        topToolbarRow.Controls.Add(new Panel { Dock = DockStyle.Left, Width = 8 });
        topToolbarRow.Controls.Add(_backBtn);

        // Row 2: Session Controls & Audio Output Volume
        var bottomToolbarRow = new Panel
        {
            Dock = DockStyle.Bottom,
            Height = 34
        };

        _newRaidBtn = UiTheme.MakeButton("New Session", UiTheme.CardElevated, UiTheme.TextPrimary);
        _newRaidBtn.Dock = DockStyle.Left;
        _newRaidBtn.Width = 104;
        _newRaidBtn.Click += (_, _) => ResetRaidSession();

        _voiceBtn = UiTheme.MakeButton("Voice Model", UiTheme.CardElevated, UiTheme.TextPrimary);
        _voiceBtn.Dock = DockStyle.Left;
        _voiceBtn.Width = 104;
        _voiceBtn.Click += async (_, _) => await OpenVoiceModelPickerAsync();

        _apiKeyBtn = UiTheme.MakeButton("API Key", UiTheme.AccentBlue, Color.White);
        _apiKeyBtn.Dock = DockStyle.Left;
        _apiKeyBtn.Width = 88;
        _apiKeyBtn.Click += (_, _) => UpdateApiKeyFromWindow();

        _trayMinBtn = UiTheme.MakeButton("To Tray", UiTheme.CardElevated, UiTheme.TextSecondary);
        _trayMinBtn.Dock = DockStyle.Right;
        _trayMinBtn.Width = 82;
        _trayMinBtn.Click += (_, _) => MinimizeToTray();

        int initialVol = Math.Clamp(_settings.VolumePercent, 0, 100);
        _volumeSlider.Dock = DockStyle.Right;
        _volumeSlider.Width = 110;
        _volumeSlider.Minimum = 0;
        _volumeSlider.Maximum = 100;
        _volumeSlider.TickFrequency = 10;
        _volumeSlider.Value = initialVol;
        _volumeSlider.AutoSize = false;
        _volumeSlider.Height = 30;
        _volumeSlider.BackColor = UiTheme.CardBg;
        _volumeSlider.ValueChanged += (_, _) =>
        {
            _volumeLabel.Text = $"Vol {_volumeSlider.Value}%";
            _speakerPlayer.SetVolumePercent(_volumeSlider.Value);
            _settings.VolumePercent = _volumeSlider.Value;
            AppSettingsStore.Save(_settings);
        };
        _speakerPlayer.SetVolumePercent(initialVol);

        _volumeLabel.Text = $"Vol {initialVol}%";
        _volumeLabel.Dock = DockStyle.Right;
        _volumeLabel.Width = 64;
        _volumeLabel.TextAlign = ContentAlignment.MiddleRight;
        _volumeLabel.ForeColor = UiTheme.TextSecondary;
        _volumeLabel.Font = UiTheme.FontSmallBold;

        bottomToolbarRow.Controls.Add(_apiKeyBtn);
        bottomToolbarRow.Controls.Add(new Panel { Dock = DockStyle.Left, Width = 8 });
        bottomToolbarRow.Controls.Add(_voiceBtn);
        bottomToolbarRow.Controls.Add(new Panel { Dock = DockStyle.Left, Width = 8 });
        bottomToolbarRow.Controls.Add(_newRaidBtn);

        bottomToolbarRow.Controls.Add(_trayMinBtn);
        bottomToolbarRow.Controls.Add(new Panel { Dock = DockStyle.Right, Width = 10 });
        bottomToolbarRow.Controls.Add(_volumeSlider);
        bottomToolbarRow.Controls.Add(_volumeLabel);

        headerContainer.Controls.Add(bottomToolbarRow);
        headerContainer.Controls.Add(topToolbarRow);

        RefreshModeUi();

        // Status Strip
        var statusStrip = new Panel
        {
            Dock = DockStyle.Top,
            Height = 32,
            BackColor = UiTheme.InputBg,
            Padding = new Padding(14, 0, 14, 0)
        };
        _statusLabel.Dock = DockStyle.Fill;
        _statusLabel.ForeColor = UiTheme.AccentPrimarySoft;
        _statusLabel.Font = UiTheme.FontSmallBold;
        _statusLabel.TextAlign = ContentAlignment.MiddleLeft;
        _statusLabel.Text = "INITIALIZING LOCAL VOICE ENGINE...";
        statusStrip.Controls.Add(_statusLabel);

        // Progress & Live Recording Banners
        _downloadProgressBar.Dock = DockStyle.Top;
        _downloadProgressBar.Height = 10;
        _downloadProgressBar.Minimum = 0;
        _downloadProgressBar.Maximum = 100;
        _downloadProgressBar.Value = 0;
        _downloadProgressBar.Style = ProgressBarStyle.Continuous;
        _downloadProgressBar.Visible = false;

        _listenBanner.Dock = DockStyle.Top;
        _listenBanner.Height = 46;
        _listenBanner.BackColor = Color.FromArgb(140, 24, 24);
        _listenBanner.Padding = new Padding(14, 7, 14, 7);
        _listenBanner.Visible = false;

        _listenLabel.Dock = DockStyle.Fill;
        _listenLabel.TextAlign = ContentAlignment.MiddleLeft;
        _listenLabel.Font = UiTheme.FontBodyBold;
        _listenLabel.ForeColor = Color.White;
        _listenLabel.Text = "● LISTENING (0.0s)";

        _micLevelBar.Dock = DockStyle.Right;
        _micLevelBar.Width = 170;
        _micLevelBar.Style = ProgressBarStyle.Continuous;
        _micLevelBar.Maximum = 100;
        _micLevelBar.Value = 0;

        _listenBanner.Controls.Add(_listenLabel);
        _listenBanner.Controls.Add(_micLevelBar);

        // Footer Bar with Version Area
        // Footer Bar with Version Area
        var footerBar = new Panel
        {
            Dock = DockStyle.Bottom,
            Height = 26,
            BackColor = UiTheme.CardBg,
            Padding = new Padding(14, 0, 14, 0)
        };
        footerBar.Paint += (_, e) =>
        {
            using var pen = new Pen(UiTheme.BorderSubtle, 1);
            e.Graphics.DrawLine(pen, 0, 0, footerBar.Width, 0);
        };

        var commsFooterAboutLabel = new Label
        {
            Text = $"About  ·  {AppInfo.AppName} {AppInfo.Version}",
            Dock = DockStyle.Right,
            AutoSize = true,
            Cursor = Cursors.Hand,
            TextAlign = ContentAlignment.MiddleRight,
            Font = UiTheme.FontSmall,
            ForeColor = UiTheme.TextMuted
        };
        commsFooterAboutLabel.MouseEnter += (_, _) => commsFooterAboutLabel.ForeColor = UiTheme.AccentPrimarySoft;
        commsFooterAboutLabel.MouseLeave += (_, _) => commsFooterAboutLabel.ForeColor = UiTheme.TextMuted;
        commsFooterAboutLabel.Click += (_, _) =>
        {
            using var about = new AboutDialog();
            about.ShowDialog(this);
        };

        footerBar.Controls.Add(commsFooterAboutLabel);

        // Main Workspace Body
        var bodyContainer = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = UiTheme.WindowBg,
            Padding = new Padding(16, 14, 16, 14)
        };

        // Reference Maps Card (Clean 4x2 Grid — Arena Breakout: Infinite only)
        _mapsCard = UiTheme.MakeCard(new Padding(14, 10, 14, 12));
        _mapsCard.Dock = DockStyle.Top;
        _mapsCard.Height = 132;

        var mapsHeader = new Label
        {
            Text = "REFERENCE MAPS",
            Dock = DockStyle.Top,
            Height = 22,
            Font = UiTheme.FontSection,
            ForeColor = UiTheme.AccentPrimarySoft
        };

        var mapGrid = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 4,
            RowCount = 2,
            Padding = new Padding(0, 6, 0, 0)
        };
        for (int c = 0; c < 4; c++)
            mapGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25f));
        for (int r = 0; r < 2; r++)
            mapGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 50f));

        for (int i = 0; i < Maps.Length; i++)
        {
            var map = Maps[i];
            int col = i % 4;
            int row = i / 4;

            var btn = UiTheme.MakeButton(map.Label, UiTheme.CardElevated, UiTheme.TextPrimary, UiTheme.FontSmallBold, UiTheme.BorderAccent);
            btn.Dock = DockStyle.Fill;
            btn.Margin = new Padding(
                col == 0 ? 0 : 4,
                row == 0 ? 0 : 4,
                col == 3 ? 0 : 4,
                row == 1 ? 0 : 4
            );
            btn.Click += (_, _) => OpenMapViewer(map);
            mapGrid.Controls.Add(btn, col, row);
        }

        _mapsCard.Controls.Add(mapGrid);
        _mapsCard.Controls.Add(mapsHeader);

        // Comms Log Card
        var commsCard = UiTheme.MakeCard(new Padding(14, 10, 14, 14));
        commsCard.Dock = DockStyle.Fill;

        var commsHeader = new Label
        {
            Text = "COMMS TRANSCRIPT",
            Dock = DockStyle.Top,
            Height = 22,
            Font = UiTheme.FontSection,
            ForeColor = UiTheme.AccentPrimarySoft
        };

        _outputBox.Dock = DockStyle.Fill;
        _outputBox.BackColor = UiTheme.InputBg;
        _outputBox.ForeColor = UiTheme.TextPrimary;
        _outputBox.Font = UiTheme.FontBody;
        _outputBox.BorderStyle = BorderStyle.None;
        _outputBox.ReadOnly = true;
        _outputBox.Text = GetWelcomeText();

        var transcriptInset = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = UiTheme.InputBg,
            Padding = new Padding(12, 10, 12, 10)
        };
        transcriptInset.Controls.Add(_outputBox);

        commsCard.Controls.Add(transcriptInset);
        commsCard.Controls.Add(new Panel { Dock = DockStyle.Top, Height = 6 });
        commsCard.Controls.Add(commsHeader);

        _mapsSpacer = new Panel { Dock = DockStyle.Top, Height = 12 };

        bodyContainer.Controls.Add(_mapsCard);
        bodyContainer.Controls.Add(_mapsSpacer);
        bodyContainer.Controls.Add(commsCard);

        UpdateMapsVisibility();

        Controls.Add(bodyContainer);
        Controls.Add(footerBar);
        Controls.Add(_listenBanner);
        Controls.Add(_downloadProgressBar);
        Controls.Add(statusStrip);
        Controls.Add(headerContainer);

        _pollTimer.Tick += OnPollInputTick;
        _listenUiTimer.Tick += OnListenUiTick;

        Resize += (_, _) =>
        {
            if (WindowState == FormWindowState.Minimized)
                MinimizeToTray();
        };

        Shown += async (_, _) =>
        {
            _pollTimer.Start();
            await InitializePiperAsync();
        };
    }

    private bool ShouldShowArenaMaps() =>
        _isGameMode && string.Equals(_activeGameProfile.Id, ArenaBreakoutGameId, StringComparison.OrdinalIgnoreCase);

    private void UpdateMapsVisibility()
    {
        bool show = ShouldShowArenaMaps();
        _mapsCard.Visible = show;
        _mapsSpacer.Visible = show;
    }

    // Intercept the PTT key when the form has focus so Windows doesn't play the default system beep
    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (_ptt.Kind == PttInputKind.Keyboard && _ptt.VirtualKeyCode != 0)
        {
            Keys cleanKey = keyData & Keys.KeyCode;
            if ((uint)cleanKey == _ptt.VirtualKeyCode)
            {
                return true;
            }
        }

        return base.ProcessCmdKey(ref msg, keyData);
    }

    private void ToggleAssistantMode()
    {
        if (_isBusy || _isRecording)
        {
            MessageBox.Show("Finish or cancel the active recording/request before switching modes.", "Session Busy");
            return;
        }

        _isGameMode = !_isGameMode;
        _settings.GameMode = _isGameMode;
        AppSettingsStore.Save(_settings);

        RefreshModeUi();
        UpdateMapsVisibility();

        if (!string.IsNullOrEmpty(_piperExePath))
        {
            _statusLabel.ForeColor = UiTheme.AccentPrimarySoft;
            _statusLabel.Text = GetStandbyStatusText();
        }
    }

    private void RefreshModeUi()
    {
        if (_isGameMode)
        {
            _modeToggleBtn.Text = "Mode: Game";
            _modeToggleBtn.BackColor = UiTheme.AccentPrimary;
            _modeToggleBtn.ForeColor = Color.White;
            _modeToggleBtn.FlatAppearance.MouseOverBackColor = ControlPaint.Light(UiTheme.AccentPrimary, 0.14f);
            _modeToggleBtn.FlatAppearance.MouseDownBackColor = ControlPaint.Dark(UiTheme.AccentPrimary, 0.14f);
            _gameProfileCombo.Enabled = true;
        }
        else
        {
            _modeToggleBtn.Text = "Mode: General AI";
            _modeToggleBtn.BackColor = UiTheme.AccentBlue;
            _modeToggleBtn.ForeColor = Color.White;
            _modeToggleBtn.FlatAppearance.MouseOverBackColor = ControlPaint.Light(UiTheme.AccentBlue, 0.14f);
            _modeToggleBtn.FlatAppearance.MouseDownBackColor = ControlPaint.Dark(UiTheme.AccentBlue, 0.14f);
            _gameProfileCombo.Enabled = false;
        }
    }

    private string GetActiveSystemPrompt() =>
        _isGameMode ? _activeGameProfile.SystemPrompt : GameProfileCatalog.GeneralAiSystemPrompt;

    private string GetActiveModeLabel() =>
        _isGameMode ? $"GAME ({_activeGameProfile.Name})" : "GENERAL AI";

    private void ReturnToSetup()
    {
        if (_isBusy || _isRecording)
        {
            MessageBox.Show("Finish or cancel the active recording/request before returning to setup.", "Session Busy");
            return;
        }

        ReturnToSetupRequested = true;
        _exitingFromTray = true;
        _trayIcon.Visible = false;
        Close();
    }

    private void MinimizeToTray()
    {
        if (_exitingFromTray) return;
        Hide();
        ShowInTaskbar = false;
        _trayIcon.Visible = true;
        _trayIcon.ShowBalloonTip(
            1200,
            AppInfo.NameAndVersion,
            $"Minimized to tray · {GetActiveModeLabel()} · PTT: {_ptt.Label}",
            ToolTipIcon.Info
        );
    }

    private void RestoreFromTray()
    {
        ShowInTaskbar = true;
        Show();
        if (WindowState == FormWindowState.Minimized)
            WindowState = FormWindowState.Normal;
        Activate();
    }

    private void ExitApplication()
    {
        ReturnToSetupRequested = false;
        _exitingFromTray = true;
        _trayIcon.Visible = false;
        Close();
    }

    private void OnPollInputTick(object? sender, EventArgs e)
    {
        int vk = _ptt.PollVirtualKey;
        if (vk == 0) return;

        short state = GetAsyncKeyState(vk);
        bool isDown = (state & 0x8000) != 0;
        bool wasPressed = (state & 0x0001) != 0;

        if ((isDown || wasPressed) && !_pttKeyWasDown)
        {
            long now = Environment.TickCount64;
            if (now - _lastTriggerTicks > 250)
            {
                _lastTriggerTicks = now;
                _ = HandlePushToTalkToggleAsync();
            }
        }
        _pttKeyWasDown = isDown;
    }

    private string? ResolveApiKey()
    {
        if (!string.IsNullOrWhiteSpace(_settings.ApiKey))
            return _settings.ApiKey.Trim();

        string? envKey = Environment.GetEnvironmentVariable("GEMINI_API_KEY");
        return string.IsNullOrWhiteSpace(envKey) ? null : envKey.Trim();
    }

    private void UpdateApiKeyFromWindow()
    {
        using var dlg = new ApiKeyDialog(_settings.ApiKey);
        if (dlg.ShowDialog(this) != DialogResult.OK)
            return;

        _settings.ApiKey = string.IsNullOrWhiteSpace(dlg.ApiKeyValue) ? null : dlg.ApiKeyValue;
        AppSettingsStore.Save(_settings);

        _outputBox.Text = string.IsNullOrWhiteSpace(_settings.ApiKey)
            ? "[API Key cleared in settings.json]"
            : "[API Key updated and saved to settings.json]";
    }

    private void OpenMapViewer(MapDefinition map)
    {
        if (!ShouldShowArenaMaps())
            return;

        Directory.CreateDirectory(_mapsFolderPath);

        string? foundPath = map.CandidateFileNames
            .Select(name => Path.Combine(_mapsFolderPath, name))
            .FirstOrDefault(File.Exists);

        if (foundPath == null)
        {
            MessageBox.Show(
                $"No map image found for '{map.Label}' in:\n{_mapsFolderPath}\n\nPlace an image file there (e.g. {map.CandidateFileNames[0]}).",
                "Map Image Missing",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
            return;
        }

        using var viewer = new MapViewerForm(map.Label, foundPath, _secondaryScreen);
        viewer.ShowDialog(this);
    }

    private string GetWelcomeText() =>
        $"SESSION #{_raidNumber} ONLINE   ·   MODE: {GetActiveModeLabel()}   ·   PTT: {_ptt.Label}\n" +
        $"──────────────────────────────────────────────────────────────────\n" +
        $"  1. Press {_ptt.Label} once to capture {_config.TargetScreen.DeviceName} and open mic.\n" +
        $"  2. Press {_ptt.Label} again to transmit frame + voice for response.\n" +
        $"  3. Toggle 'Mode: Game / General AI' or switch the game dropdown anytime.\n\n" +
        $"Maps Folder : {_mapsFolderPath}\n" +
        $"Settings    : {AppSettingsStore.SettingsFilePath}";

    private void ResetRaidSession()
    {
        if (_isBusy || _isRecording) return;

        _raidHistory.Clear();
        _calloutCount = 0;
        _raidNumber++;
        _outputBox.Text = GetWelcomeText();
        _statusLabel.Text = GetStandbyStatusText();
    }

    private async Task OpenVoiceModelPickerAsync()
    {
        if (_isBusy || _isRecording) return;

        var models = PiperLocalScanner.DiscoverModels(AppContext.BaseDirectory);
        using var picker = new VoicePickerDialog(models, _piperOnnxPath);
        if (picker.ShowDialog(this) != DialogResult.OK || picker.SelectedModel == null)
            return;

        await ApplyLocalVoiceModelAsync(picker.SelectedModel);
    }

    private async Task ApplyLocalVoiceModelAsync(LocalVoiceModelOption model)
    {
        try
        {
            _statusLabel.Text = $"LOADING VOICE ({model.VoiceKey})...";
            await Task.Run(() => EnsureSingleCodepointPhonemeMap(model.ConfigJsonPath));

            _piperOnnxPath = model.OnnxPath;
            _piperConfigJsonPath = model.ConfigJsonPath;
            _settings.VoiceModelPath = model.OnnxPath;
            AppSettingsStore.Save(_settings);
            _statusLabel.Text = GetStandbyStatusText();
        }
        catch (Exception ex)
        {
            _piperOnnxPath = null;
            _piperConfigJsonPath = null;
            _statusLabel.Text = $"PIPER FALLBACK (SAPI): {ex.Message}";
            _outputBox.Text += $"\n\n[Piper Diagnostic]: {ex.Message}";
        }
    }

    private static string? FindPiperExecutable(string rootDir)
    {
        if (!Directory.Exists(rootDir)) return null;

        string[] candidates = Directory.GetFiles(rootDir, "piper*.exe", SearchOption.AllDirectories);
        return candidates
            .OrderBy(p => Path.GetFileName(p).Equals("piper.exe", StringComparison.OrdinalIgnoreCase) ? 0 : 1)
            .ThenBy(p => p.Length)
            .FirstOrDefault();
    }

    private static void EnsureSingleCodepointPhonemeMap(string? jsonConfigPath)
    {
        if (string.IsNullOrWhiteSpace(jsonConfigPath) || !File.Exists(jsonConfigPath))
            return;

        string rawJson = File.ReadAllText(jsonConfigPath, Encoding.UTF8);
        var rootNode = JsonNode.Parse(rawJson) as JsonObject;
        if (rootNode is null)
            return;

        if (rootNode["phoneme_id_map"] is not JsonObject phonemeMap)
            return;

        var keysToRemove = new List<string>();
        foreach (var kvp in phonemeMap)
        {
            if (kvp.Key.EnumerateRunes().Count() > 1)
            {
                keysToRemove.Add(kvp.Key);
            }
        }

        if (keysToRemove.Count == 0)
            return;

        string backupPath = jsonConfigPath + ".bak";
        if (!File.Exists(backupPath))
            File.Copy(jsonConfigPath, backupPath);

        foreach (string key in keysToRemove)
        {
            phonemeMap.Remove(key);
        }

        string updatedJson = rootNode.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(jsonConfigPath, updatedJson, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
    }

    private async Task InitializePiperAsync()
    {
        try
        {
            string baseDir = AppContext.BaseDirectory;
            string piperDir = Path.Combine(baseDir, "piper");
            Directory.CreateDirectory(piperDir);

            string? piperExe = FindPiperExecutable(baseDir);
            if (piperExe == null)
            {
                _downloadProgressBar.Visible = true;
                _downloadProgressBar.Value = 0;
                _statusLabel.Text = "PREPARING PIPER DOWNLOAD... 0%";

                var progress = new Progress<DownloadProgressInfo>(info =>
                {
                    if (IsDisposed || !IsHandleCreated) return;
                    _downloadProgressBar.Visible = true;
                    _downloadProgressBar.Value = Math.Clamp(info.Percent, 0, 100);
                    _statusLabel.Text = info.StatusText;
                });

                await PiperReleaseDownloader.DownloadAndExtractWindowsPiperAsync(baseDir, progress);
                await Task.Delay(250);
                _downloadProgressBar.Visible = false;

                piperExe = FindPiperExecutable(baseDir)
                    ?? throw new FileNotFoundException("Piper downloaded, but piper.exe could not be located.");
            }

            string piperWorkingDir = Path.GetDirectoryName(piperExe) ?? piperDir;
            _piperExePath = piperExe;
            _piperWorkingDir = piperWorkingDir;

            if (string.IsNullOrWhiteSpace(_config.VoiceModelPath) || !File.Exists(_config.VoiceModelPath))
                throw new FileNotFoundException("No local Piper .onnx voice model was selected or found.");

            string? jsonConfig = PiperLocalScanner.FindConfigForModel(_config.VoiceModelPath)
                ?? throw new FileNotFoundException($"Missing JSON config next to '{Path.GetFileName(_config.VoiceModelPath)}'.");

            EnsureSingleCodepointPhonemeMap(jsonConfig);

            _piperOnnxPath = _config.VoiceModelPath;
            _piperConfigJsonPath = jsonConfig;

            _downloadProgressBar.Visible = false;
            _statusLabel.Text = GetStandbyStatusText();
        }
        catch (Exception ex)
        {
            _downloadProgressBar.Visible = false;
            _piperOnnxPath = null;
            _piperConfigJsonPath = null;
            _statusLabel.Text = $"PIPER FALLBACK (SAPI): {ex.Message}";
            _outputBox.Text += $"\n\n[Piper Diagnostic]: {ex.Message}";
        }
    }

    private void OnListenUiTick(object? sender, EventArgs e)
    {
        if (!_isRecording) return;

        _micRecorder.PollBuffers();

        double elapsedSec = (DateTime.UtcNow - _recordStartUtc).TotalSeconds;
        _pulseBright = !_pulseBright;
        _listenBanner.BackColor = _pulseBright
            ? Color.FromArgb(185, 28, 28)
            : Color.FromArgb(120, 20, 20);

        _listenLabel.Text = $"● LISTENING ({elapsedSec:0.0}s)";

        float level = _micRecorder.CurrentLevel01;
        int barVal = Math.Clamp((int)(Math.Sqrt(level) * 115f), 0, 100);
        _micLevelBar.Value = barVal;
    }

    private static string SanitizeForPiper(string text)
    {
        var sb = new StringBuilder(text.Length);
        foreach (char c in text)
        {
            if (c is '\r' or '\n' or '\t' || (c >= 0x20 && c <= 0x7E))
            {
                sb.Append(c);
            }
            else if (c is '—' or '–')
            {
                sb.Append('-');
            }
            else if (c is '’' or '‘')
            {
                sb.Append('\'');
            }
            else if (c is '“' or '”')
            {
                sb.Append('"');
            }
        }

        string cleaned = sb.ToString()
            .Replace("\r\n", " ")
            .Replace("\n", " ")
            .Replace("\r", " ")
            .Trim();

        return string.IsNullOrWhiteSpace(cleaned)
            ? "Command standing by. Repeat last."
            : cleaned;
    }

    private async Task<byte[]> RunPiperDirectAsync(string text)
    {
        if (string.IsNullOrEmpty(_piperExePath) || string.IsNullOrEmpty(_piperOnnxPath))
            return Array.Empty<byte>();

        string workingDir = _piperWorkingDir ?? Path.GetDirectoryName(_piperExePath)!;
        string espeakDataDir = Path.Combine(workingDir, "espeak-ng-data");
        string tempOutWav = Path.Combine(Path.GetTempPath(), $"omacomms_piper_{Guid.NewGuid():N}.wav");

        try
        {
            var args = new StringBuilder();
            args.Append($"--model \"{_piperOnnxPath}\" ");
            if (!string.IsNullOrEmpty(_piperConfigJsonPath) && File.Exists(_piperConfigJsonPath))
            {
                args.Append($"--config \"{_piperConfigJsonPath}\" ");
            }
            if (Directory.Exists(espeakDataDir))
            {
                args.Append($"--espeak_data \"{espeakDataDir}\" ");
            }
            args.Append("--length_scale 0.95 ");
            args.Append($"--output_file \"{tempOutWav}\"");

            var psi = new ProcessStartInfo
            {
                FileName = _piperExePath,
                Arguments = args.ToString(),
                WorkingDirectory = workingDir,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
                StandardInputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false)
            };

            using var proc = Process.Start(psi) ?? throw new InvalidOperationException("Failed to start piper.exe.");
            await proc.StandardInput.WriteLineAsync(text);
            await proc.StandardInput.FlushAsync();
            proc.StandardInput.Close();

            string stderr = await proc.StandardError.ReadToEndAsync();
            await proc.WaitForExitAsync();

            if (!File.Exists(tempOutWav))
                throw new InvalidOperationException($"piper.exe exited ({proc.ExitCode}) without output. {stderr}".Trim());

            byte[] bytes = await File.ReadAllBytesAsync(tempOutWav);
            if (bytes.Length <= 44)
                throw new InvalidOperationException($"piper.exe produced empty audio ({bytes.Length}B, exit {proc.ExitCode}). {stderr}".Trim());

            return bytes;
        }
        finally
        {
            try { if (File.Exists(tempOutWav)) File.Delete(tempOutWav); } catch { }
        }
    }

    private async Task<byte[]> SynthesizeCommandWavAsync(string text)
    {
        string cleanText = SanitizeForPiper(text.Replace("*", "").Replace("#", ""));

        if (!string.IsNullOrEmpty(_piperExePath) && !string.IsNullOrEmpty(_piperOnnxPath))
        {
            try
            {
                byte[] piperWav = await RunPiperDirectAsync(cleanText);
                if (piperWav.Length > 44)
                    return piperWav;
            }
            catch (Exception ex)
            {
                _outputBox.Text += $"\n\n[Piper Error]: {ex.Message}";
            }
        }

        return await Task.Run(() => SynthesizeWindowsFallbackWav(cleanText));
    }

    private static byte[] SynthesizeWindowsFallbackWav(string cleanText)
    {
        using var synth = new SpeechSynthesizer();
        synth.Rate = 1;
        synth.Volume = 100;

        try
        {
            synth.SelectVoiceByHints(VoiceGender.Female, VoiceAge.Adult);
        }
        catch
        {
        }

        using var wavStream = new MemoryStream();
        synth.SetOutputToWaveStream(wavStream);
        synth.Speak(cleanText);
        synth.SetOutputToNull();
        return wavStream.ToArray();
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        _raidHistory.Clear();
        AppSettingsStore.Save(_settings);

        _pollTimer.Stop();
        _pollTimer.Dispose();
        _listenUiTimer.Stop();
        _listenUiTimer.Dispose();

        _trayIcon.Visible = false;
        _trayIcon.Dispose();
        _trayMenu.Dispose();
        _idleIcon.Dispose();
        _activeIcon.Dispose();

        _micRecorder.Dispose();
        _speakerPlayer.Dispose();
        _http.Dispose();
        base.OnFormClosed(e);
    }

    private string GetStandbyStatusText()
    {
        string voiceName = !string.IsNullOrEmpty(_piperOnnxPath)
            ? Path.GetFileNameWithoutExtension(_piperOnnxPath)
            : "SAPI";
        string voiceState = !string.IsNullOrEmpty(_piperExePath) && !string.IsNullOrEmpty(_piperOnnxPath)
            ? $"Piper: {voiceName}"
            : $"Fallback: {voiceName}";
        return $"SESSION #{_raidNumber}  ·  {GetActiveModeLabel()}  ·  {voiceState}  |  Mic #{_config.MicDeviceId} → Spk #{_config.SpeakerDeviceId}";
    }

    private async Task HandlePushToTalkToggleAsync()
    {
        if (_isBusy) return;

        if (!_isRecording)
        {
            _speakerPlayer.PlayRadioTick(micOpened: true);
            _capturedBase64Image = CaptureMonitorAsBase64Jpeg(_config.TargetScreen, quality: 75L);
            _micRecorder.Start();
            _recordStartUtc = DateTime.UtcNow;
            _isRecording = true;

            _trayIcon.Icon = _activeIcon;
            _trayIcon.Text = $"{AppInfo.AppName} — Recording";
            _listenBanner.Visible = true;
            _micLevelBar.Value = 0;
            _listenLabel.Text = "● LISTENING (0.0s)";
            _statusLabel.ForeColor = UiTheme.AccentPrimarySoft;
            _statusLabel.Text = $"MIC ACTIVE ({GetActiveModeLabel()}) — Press {_ptt.Label} again to transmit";
            _listenUiTimer.Start();
        }
        else
        {
            _speakerPlayer.PlayRadioTick(micOpened: false);
            _listenUiTimer.Stop();
            _isRecording = false;
            _listenBanner.Visible = false;
            _trayIcon.Icon = _idleIcon;
            _trayIcon.Text = $"{AppInfo.AppName} — Processing";
            _isBusy = true;
            _statusLabel.ForeColor = UiTheme.AccentBlue;
            _statusLabel.Text = "TRANSMITTING TO AI...";

            try
            {
                byte[] wavBytes = _micRecorder.StopAndBuildWav();
                string imageToSend = _capturedBase64Image ?? CaptureMonitorAsBase64Jpeg(_config.TargetScreen, quality: 75L);

                string reply = await SendFrameAndVoiceToCommandAsync(imageToSend, wavBytes);
                if (string.IsNullOrWhiteSpace(reply))
                    reply = _isGameMode ? "Command standing by. Repeat last." : "Ready to help. Please repeat that.";

                _calloutCount++;
                RecordRaidTurn("user", $"Turn #{_calloutCount} in {GetActiveModeLabel()} (voice + screen frame attached).");
                RecordRaidTurn("model", reply);

                _outputBox.Text = $"[{DateTime.Now:HH:mm:ss}]  SESSION #{_raidNumber}  ·  {GetActiveModeLabel()}  ·  TURN #{_calloutCount}\n" +
                                  $"──────────────────────────────────────────────────────────────────\n{reply}";
                _statusLabel.ForeColor = UiTheme.AccentPrimarySoft;
                _statusLabel.Text = "SPEAKING RESPONSE...";

                byte[] ttsWav = await SynthesizeCommandWavAsync(reply);
                string playResult = await _speakerPlayer.PlayWavAsync(ttsWav);
                if (!playResult.StartsWith("OK"))
                {
                    _outputBox.Text += $"\n\n[Audio Status]: {playResult}";
                }

                _trayIcon.Text = $"{AppInfo.NameAndVersion} — Ready";
                _statusLabel.ForeColor = UiTheme.AccentPrimarySoft;
                _statusLabel.Text = GetStandbyStatusText();
            }
            catch (Exception ex)
            {
                _outputBox.Text = $"COMMS ERROR: {ex.Message}";
                _statusLabel.ForeColor = UiTheme.AccentPrimarySoft;
                _statusLabel.Text = $"COMMS ERROR  |  Press {_ptt.Label} to retry";
                _trayIcon.Text = $"{AppInfo.AppName} — Error";
            }
            finally
            {
                _capturedBase64Image = null;
                _isBusy = false;
            }
        }
    }

    private void RecordRaidTurn(string role, string text)
    {
        _raidHistory.Add(new RaidTurn(role, text));
        while (_raidHistory.Count > MaxHistoryTurns)
        {
            _raidHistory.RemoveAt(0);
        }
    }

    private List<object> BuildContentsPayload(string base64Image, byte[] wavBytes)
    {
        var contents = new List<object>();

        string expectedRole = "user";
        foreach (var turn in _raidHistory)
        {
            if (turn.Role != expectedRole)
                continue;

            contents.Add(new
            {
                role = turn.Role,
                parts = new object[]
                {
                    new { text = turn.Text }
                }
            });

            expectedRole = expectedRole == "user" ? "model" : "user";
        }

        if (contents.Count > 0 && expectedRole == "model")
        {
            contents.RemoveAt(contents.Count - 1);
        }

        string promptText = _isGameMode
            ? $"Raid #{_raidNumber} active callout #{_calloutCount + 1} ({_activeGameProfile.Name}). Operator voice attached with live screen feed. {_activeGameProfile.UserPromptPrefix}"
            : $"Session #{_raidNumber} turn #{_calloutCount + 1}. User voice attached with live screen feed. Answer concisely and helpfully.";

        contents.Add(new
        {
            role = "user",
            parts = new object[]
            {
                new { text = promptText },
                new
                {
                    inline_data = new
                    {
                        mime_type = "image/jpeg",
                        data = base64Image
                    }
                },
                new
                {
                    inline_data = new
                    {
                        mime_type = "audio/wav",
                        data = Convert.ToBase64String(wavBytes)
                    }
                }
            }
        });

        return contents;
    }

    private static string CaptureMonitorAsBase64Jpeg(Screen screen, long quality)
    {
        var bounds = screen.Bounds;
        using var bmp = new Bitmap(bounds.Width, bounds.Height, PixelFormat.Format24bppRgb);
        using (var g = Graphics.FromImage(bmp))
        {
            g.CopyFromScreen(bounds.Location, Point.Empty, bounds.Size);
        }

        using Image finalImg = bounds.Width > 1920
            ? new Bitmap(bmp, new Size(1920, (int)(bounds.Height * (1920.0 / bounds.Width))))
            : bmp;

        var jpegCodec = ImageCodecInfo.GetImageEncoders().First(c => c.FormatID == ImageFormat.Jpeg.Guid);
        var encoderParams = new EncoderParameters(1);
        encoderParams.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, quality);

        using var ms = new MemoryStream();
        finalImg.Save(ms, jpegCodec, encoderParams);
        return Convert.ToBase64String(ms.ToArray());
    }

    private async Task<string> SendFrameAndVoiceToCommandAsync(string base64Image, byte[] wavBytes)
    {
        string apiKey = ResolveApiKey()
            ?? throw new InvalidOperationException("No Gemini API key set. Click 'API Key' to save one in settings.json or set GEMINI_API_KEY.");

        string url = $"https://generativelanguage.googleapis.com/v1beta/models/{ModelId}:generateContent?key={apiKey}";
        string systemPrompt = GetActiveSystemPrompt();

        var payload = new
        {
            system_instruction = new
            {
                parts = new[]
                {
                    new
                    {
                        text = systemPrompt
                    }
                }
            },
            contents = BuildContentsPayload(base64Image, wavBytes),
            generationConfig = new
            {
                temperature = _isGameMode ? 0.35 : 0.5,
                maxOutputTokens = 220
            }
        };

        string json = JsonSerializer.Serialize(payload);
        using var content = new StringContent(json, Encoding.UTF8, "application/json");
        using var response = await _http.PostAsync(url, content);
        string responseJson = await response.Content.ReadAsStringAsync();

        if (!response.IsSuccessStatusCode)
            throw new Exception($"API {(int)response.StatusCode}: {responseJson}");

        using var doc = JsonDocument.Parse(responseJson);
        return doc.RootElement
            .GetProperty("candidates")[0]
            .GetProperty("content")
            .GetProperty("parts")[0]
            .GetProperty("text")
            .GetString() ?? (_isGameMode ? "Comms static. Repeat last." : "Could not read response. Please try again.");
    }
}