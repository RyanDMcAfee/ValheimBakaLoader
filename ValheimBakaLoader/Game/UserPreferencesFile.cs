using Newtonsoft.Json;
using System.Collections.Generic;

namespace ValheimBakaLoader.Game
{
    /// <summary>
    /// The exact on-disk shape of userprefs.json. Every value is nullable so
    /// that keys missing from older files fall back to the current defaults
    /// (see <see cref="UserPreferences.FromFile"/>). The JSON key names are a
    /// compatibility contract with existing installs - never rename them.
    /// </summary>
    public class UserPreferencesFile
    {
        // -- Paths --

        [JsonProperty("valheimServerPath")] public string ServerExePath { get; set; }
        [JsonProperty("valheimSaveDataFolder")] public string SaveDataFolderPath { get; set; }

        // -- App behavior --

        [JsonProperty("startWithWindows")] public bool? StartWithWindows { get; set; }
        [JsonProperty("startMinimized")] public bool? StartMinimized { get; set; }
        [JsonProperty("checkForUpdates")] public bool? CheckForUpdates { get; set; }
        [JsonProperty("autoUpdateMods")] public bool? AutoUpdateMods { get; set; }
        [JsonProperty("useHexiumSource")] public bool? UseHexiumSource { get; set; }
        [JsonProperty("autoUpdateBakaLoader")] public bool? AutoUpdateBakaLoader { get; set; }
        [JsonProperty("bepInExMaintained")] public bool? BepInExMaintained { get; set; }
        [JsonProperty("bepInExMaintenanceAsked")] public bool? BepInExMaintenanceAsked { get; set; }
        // The fact the host last closed the unattended-BepInEx notice for; see
        // UserPreferences.BepInExNoticeSeenKey and Tools.BepInExNoticeKey.
        [JsonProperty("bepInExNoticeSeenKey")] public string BepInExNoticeSeenKey { get; set; }
        // A BepInEx write the host said yes to that waits for every server on the install to
        // stop; see UserPreferences.BepInExQueuedUpdate. Absent in a 1.3.1 file.
        [JsonProperty("bepInExQueuedUpdate")] public Tools.BepInExQueuedUpdate BepInExQueuedUpdate { get; set; }
        // The stray-save-folder rows the host has waved away, by fact; see
        // UserPreferences.StraySaveFolderSeenKeys and Tools.StraySaveFolder.KeyFor.
        [JsonProperty("straySaveFolderSeenKeys")] public List<string> StraySaveFolderSeenKeys { get; set; }
        [JsonProperty("shareAnonymousStats")] public bool? ShareAnonymousStats { get; set; }
        // Random, made once per install, never sent; see Tools.AnalyticsSalt.
        [JsonProperty("analyticsSalt")] public string AnalyticsSalt { get; set; }
        [JsonProperty("saveProfileOnStart")] public bool? SaveProfileOnStart { get; set; }
        [JsonProperty("writeApplicationLogsToFile")] public bool? WriteApplicationLogsToFile { get; set; }
        // A line out and a line back per web request in the log; see UserPreferences.DetailedLog.
        [JsonProperty("detailedLog")] public bool? DetailedLog { get; set; }
        [JsonProperty("logsFolderPath")] public string LogsFolderPath { get; set; }
        [JsonProperty("enablePasswordValidation")] public bool? EnablePasswordValidation { get; set; }

        // -- Connection --
        // How the remote clients reach the internet; see UserPreferences.BypassSystemProxy
        // and UserPreferences.ForceIPv4.
        [JsonProperty("bypassSystemProxy")] public bool? BypassSystemProxy { get; set; }
        [JsonProperty("forceIPv4")] public bool? ForceIPv4 { get; set; }
        [JsonProperty("darkMode")] public bool? DarkMode { get; set; }
        [JsonProperty("plainTerminology")] public bool? PlainTerminology { get; set; }
        // Holds the window still; see UserPreferences.ReduceMotion. Absent in a 1.3.3 file.
        [JsonProperty("reduceMotion")] public bool? ReduceMotion { get; set; }
        [JsonProperty("setupCompleted")] public bool? SetupCompleted { get; set; }

        // -- Language --
        // The interface language, and the language of the words players read. See
        // UserPreferences.Language and UserPreferences.PlayerMessageLanguage.
        [JsonProperty("language")] public string Language { get; set; }
        [JsonProperty("playerMessageLanguage")] public string PlayerMessageLanguage { get; set; }
        [JsonProperty("textSize")] public string TextSize { get; set; }

        // -- Window --
        // "WIDTHxHEIGHT" in device-independent pixels (96 dpi); see UserPreferences.WindowBounds.
        [JsonProperty("windowBounds")] public string WindowBounds { get; set; }
        [JsonProperty("windowMaximized")] public bool? WindowMaximized { get; set; }
        // Which sections of the page stand open, by hall name; see UserPreferences.UiSections.
        [JsonProperty("uiSections")] public Dictionary<string, bool> UiSections { get; set; }

        // -- Integrations --

        [JsonProperty("discordWebhookUrl")] public string DiscordWebhookUrl { get; set; }
        [JsonProperty("discordWebhookThreadId")] public string DiscordWebhookThreadId { get; set; }
        [JsonProperty("discordSharingEnabled")] public bool? DiscordSharingEnabled { get; set; }
        [JsonProperty("discordShareAddress")] public bool? DiscordShareAddress { get; set; }
        [JsonProperty("discordSharePassword")] public bool? DiscordSharePassword { get; set; }
        [JsonProperty("discordEventPosts")] public bool? DiscordEventPosts { get; set; }
        [JsonProperty("discordStatusMessageId")] public string DiscordStatusMessageId { get; set; }
        [JsonProperty("discordBotName")] public string DiscordBotName { get; set; }
        [JsonProperty("discordAvatarUrl")] public string DiscordAvatarUrl { get; set; }
        [JsonProperty("discordStatusLine")] public string DiscordStatusLine { get; set; }
        [JsonProperty("discordTitle")] public string DiscordTitle { get; set; }
        [JsonProperty("discordLinkToBakaLoader")] public bool? DiscordLinkToBakaLoader { get; set; }
        [JsonProperty("discordStatusMessageSignature")] public string DiscordStatusMessageSignature { get; set; }
        [JsonProperty("customJoinDomain")] public string CustomJoinDomain { get; set; }
        // True once the single status post has been handed to the realm it described; see
        // UserPreferences.HeraldPerRealmMigrated.
        [JsonProperty("heraldPerRealmMigrated")] public bool? HeraldPerRealmMigrated { get; set; }
        // True once every realm stands on its own (1.2.17); see UserPreferences.HeraldSimplifiedMigrated.
        [JsonProperty("heraldSimplifiedMigrated")] public bool? HeraldSimplifiedMigrated { get; set; }

        // -- Nested collections --

        [JsonProperty("servers")] public List<ServerPreferencesFile> Servers { get; set; }
        [JsonProperty("worlds")] public List<WorldPreferencesFile> Worlds { get; set; }
    }
}
