using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using Newtonsoft.Json;
using ValheimBakaLoader.Tools.Logging;

namespace ValheimBakaLoader.Tools
{
    /// <summary>
    /// Outcome of provisioning an isolated server install.
    /// </summary>
    public class IsolatedInstallResult
    {
        /// <summary>Root directory of the new isolated install.</summary>
        public string InstallDirectory { get; init; }

        /// <summary>Absolute path to the server .exe inside the isolated install (set this as the profile's ServerExePath).</summary>
        public string ServerExePath { get; init; }

        /// <summary>True when loose game files were hard-linked (same volume) rather than copied.</summary>
        public bool UsedHardLinks { get; init; }
    }

    /// <summary>One root file or folder a refresh could not bring in line, and why.</summary>
    public sealed record InstallRefreshFailure(string Name, string Reason);

    /// <summary>
    /// What <see cref="IInstallIsolationService.RefreshFromBase"/> did to one isolated install.
    /// </summary>
    public sealed class InstallRefreshResult
    {
        /// <summary>
        /// True when there was no base to follow: no note naming one, the base or its exe gone,
        /// or the install folder itself gone. Nothing was read for comparison and nothing written.
        /// </summary>
        public bool NothingToDo { get; init; }

        /// <summary>The base server exe the install was compared with, or null with nothing to do.</summary>
        public string BaseExe { get; init; }

        /// <summary>Root files put in place, replaced or added, by file name.</summary>
        public IReadOnlyList<string> Refreshed { get; init; } = Array.Empty<string>();

        /// <summary>Top level folders the base has that the install was given a junction to.</summary>
        public IReadOnlyList<string> Linked { get; init; } = Array.Empty<string>();

        /// <summary>Root files and folders that should have changed and could not.</summary>
        public IReadOnlyList<InstallRefreshFailure> NotRefreshed { get; init; } = Array.Empty<InstallRefreshFailure>();

        /// <summary>
        /// Every .exe and .dll in the base root that the install still does not match once the
        /// pass is over, read again after it rather than taken from the failures, so a start
        /// that would load an old player beside new game data can be refused by name.
        /// </summary>
        public IReadOnlyList<string> StillDifferent { get; init; } = Array.Empty<string>();

        /// <summary>True when anything on disk was changed.</summary>
        public bool Changed => Refreshed.Count > 0 || Linked.Count > 0;

        /// <summary>The answer for an install with no base to follow.</summary>
        public static InstallRefreshResult Nothing { get; } = new() { NothingToDo = true };
    }

    public interface IInstallIsolationService
    {
        /// <summary>
        /// Provisions a lightweight isolated server install for a profile. The large, read-only
        /// game folders (valheim_server_Data, MonoBleedingEdge, BepInEx/core and the rest)
        /// are shared via directory JUNCTIONS, loose root files are hard-linked (same volume) or
        /// copied, and BepInEx/plugins + patchers + config + cache are REAL per-server copies so
        /// each server's mod set is fully independent. Returns the path to the isolated server .exe.
        ///
        /// Provisioning works at DIRECTORY level off a deny-list, so a game update that adds a
        /// top-level folder or new Managed assemblies is included with no code change.
        /// </summary>
        /// <param name="baseExePath">Path to the base (Steam) server .exe to derive from.</param>
        /// <param name="profileName">Profile name; sanitized into the install folder name.</param>
        /// <param name="seedPluginsFromBase">When true, copies mods into the new install so it
        /// starts as a clone; when false, the new install starts with no mods.</param>
        /// <param name="seedSourceBepInExDir">Optional BepInEx directory to seed mods/configs FROM
        /// (e.g. the active server's, which may itself be an isolated install). Null seeds from the
        /// base install's own BepInEx.</param>
        IsolatedInstallResult ProvisionInstall(string baseExePath, string profileName, bool seedPluginsFromBase,
            string seedSourceBepInExDir = null);

        /// <summary>
        /// True when <paramref name="installDir"/> lives under a BakaLoader-managed instances root
        /// (and is therefore safe to reclaim). Base/Steam installs and save folders return false.
        /// </summary>
        bool IsManagedInstall(string installDir);

        /// <summary>
        /// Junction-safe recursive delete of a BakaLoader-provisioned install. Reparse points
        /// (junctions to shared game data) are UNLINKED, never followed, so this can never delete
        /// the shared 1.5&#160;GB game files or the base BepInEx. Throws if the directory is not a
        /// managed install.
        /// </summary>
        void DeleteInstall(string installDir);

        /// <summary>
        /// Every isolated install BakaLoader has provisioned from this base, whether or not it
        /// is still attached to a profile. Empty when there is no instances root, which is the
        /// ordinary single-install case.
        /// </summary>
        IReadOnlyList<string> ManagedInstallDirectories(string baseExePath);

        /// <summary>
        /// Gives one already-provisioned isolated install the BepInEx sharing it does not have
        /// yet, and answers whether anything was created.
        /// <para>
        /// <see cref="ProvisionInstall"/> only ever walks the folders the base install already
        /// carries, so a profile provisioned before BepInEx existed has no BepInEx folder at
        /// all: no core junction, no patchers folder, no loader files beside the exe. It
        /// would run vanilla forever with nothing saying so. This is the step that closes
        /// that, run after BepInEx lands in the base.
        /// </para>
        /// <para>
        /// It only ever CREATES what is missing. A folder that is already there, junction or
        /// real, is left exactly as it is: an install that diverged on purpose is not
        /// something to silently undo, and a real core folder holds files this has no business
        /// deleting.
        /// </para>
        /// </summary>
        bool EnsureSharedBepInEx(string baseExePath, string installDir);

        /// <summary>
        /// Brings the loose root files of one isolated install in line with the base its note
        /// names, and gives it a junction to any top level folder the base has gained since.
        /// <para>
        /// The folders follow the base on their own because they are junctions. The root files
        /// do not: they are hard links, and Steam replaces a file by writing a new one and
        /// swapping it in, which leaves the link holding the old bytes. After a game update the
        /// install then ran an old valheim_server.exe and UnityPlayer.dll against new game
        /// data, and Unity refused to load it. This runs before every start of such an install.
        /// </para>
        /// <para>
        /// It only ever writes inside the install, never throws for one bad file, and answers
        /// what it changed and what it could not. The host's own doorstop_config.ini and start
        /// scripts are only added when missing, and BakaLoader's bookkeeping never travels.
        /// </para>
        /// <para>
        /// The default answer is "nothing to do", which is what every stand in that predates
        /// this keeps saying.
        /// </para>
        /// </summary>
        InstallRefreshResult RefreshFromBase(string installDir) => InstallRefreshResult.Nothing;
    }

    /// <summary>
    /// Builds and tears down per-server "isolated installs": a real directory that looks like a
    /// full Valheim dedicated-server install but shares the bulky read-only game files with the
    /// base install through Windows directory junctions, keeping only each server's mods
    /// (BepInEx/plugins + config + cache) as independent copies. This gives every server a
    /// distinct mod set without duplicating the multi-gigabyte game install.
    /// </summary>
    public class InstallIsolationService : IInstallIsolationService
    {
        /// <summary>Folder that holds all BakaLoader-provisioned isolated installs.</summary>
        public const string InstancesRootName = ".bakaloader-instances";

        /// <summary>
        /// The note an isolated install carries naming the base it was made from.
        /// <para>
        /// It exists because <see cref="FallbackInstancesRoot"/> is ONE folder shared by every
        /// base whose own parent could not be written to, and a path there says nothing about
        /// which base an instance under it came from. The executable's file name is no help
        /// either: every Valheim dedicated server on the machine is called valheim_server.exe.
        /// </para>
        /// </summary>
        public const string InstanceMarkerName = ".bakaloader-instance.json";

        /// <summary>
        /// The instances root used when the folder beside the base install cannot be written,
        /// which a server under Program Files without administrator rights cannot be. ONE
        /// definition, because <see cref="GetInstancesRoot"/>, CandidateInstancesRoots and the
        /// BepInEx sharing rule all have to name the same folder; two copies of this path
        /// drifting apart is exactly how an install escapes a refusal that names it.
        /// </summary>
        public static string FallbackInstancesRoot => Path.Combine(
            AppDataRoot.LocalRoot,
            "BakaLoader", InstancesRootName);

        /// <summary>
        /// BakaLoader's own bookkeeping beside a server executable. These are never shared into
        /// an isolated install: the BepInEx note describes the BASE install's loader, and an
        /// instance carrying a hard link to it would answer questions about an install it is
        /// not, while its own stamp names the base it came from and is per install by
        /// definition.
        /// </summary>
        private static readonly string[] BookkeepingFileNames =
        {
            BepInExMarkerFile.FileName,
            InstanceMarkerName,
        };

        private static bool IsBookkeepingFile(string path) =>
            BookkeepingFileNames.Contains(Path.GetFileName(path), StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// Loose files that sit in a BepInEx root and describe THAT install rather than the
        /// loader, so a new realm must not be born holding the other realm's copy.
        /// <para>
        /// items.json is the one that bit. The indexer plugin writes it at the BepInEx root and
        /// it names every prefab the MOD SET of that install provides, so a realm provisioned
        /// with no mods at all inherited a catalog describing mods it does not have: the spawn
        /// picker offered them, the spawn validator accepted them because they were in the
        /// catalog, and the running server had no such prefab. LogOutput.log is the loader's
        /// own record of what it loaded on the install it sat in, and a new realm opening its
        /// loader log to read a copy of another realm's session is a lie of the same kind.
        /// </para>
        /// </summary>
        private static readonly string[] PerInstallLooseFileNames =
        {
            "items.json",
            "LogOutput.log",
        };

        /// <summary>
        /// Folders under a BepInEx root that are bookkeeping about the BASE install's loader.
        /// <para>
        /// The backup folder holds the whole BepInEx core and the loose loader files as they
        /// were BEFORE BakaLoader touched them, which is tens of megabytes, and the only thing
        /// that ever reads or prunes it works on the base install. Deep-copying it into every
        /// instance duplicated all of it forever and handed the copy an adoption mark claiming
        /// to be "the BepInEx you had before BakaLoader" for an install that never had one.
        /// </para>
        /// </summary>
        private static readonly string[] BaseInstallOnlyBepInExDirs =
        {
            BepInExService.BackupDirName,
        };

        /// <summary>The note one isolated install carries about where it came from.</summary>
        private sealed class InstanceMarker
        {
            [JsonProperty("schema")]
            public int Schema { get; set; }

            /// <summary>The base server executable this install was provisioned from.</summary>
            [JsonProperty("baseExe")]
            public string BaseExe { get; set; }

            [JsonProperty("stampedUtc")]
            public DateTime StampedUtc { get; set; }
        }

        /// <summary>Writes the note naming the base an isolated install was made from.</summary>
        private void StampInstance(string installDir, string baseExePath)
        {
            try
            {
                File.WriteAllText(Path.Combine(installDir, InstanceMarkerName),
                    JsonConvert.SerializeObject(new InstanceMarker
                    {
                        Schema = 1,
                        BaseExe = Path.GetFullPath(baseExePath),
                        StampedUtc = DateTime.UtcNow,
                    }, Formatting.Indented));
            }
            catch (Exception e)
            {
                // A stamp that could not be written costs precision in the shared fallback
                // root and nothing else, so it never fails a provision.
                Logger.Debug("Could not stamp the isolated install {0}: {1}", installDir, e.Message);
            }
        }

        /// <summary>
        /// The base an isolated install says it was made from, or null when it carries no note.
        /// Null is not "no base": an install provisioned before the note existed has none, and
        /// is treated exactly as it was before.
        /// </summary>
        public static string RecordedBaseExe(string installDir)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(installDir)) return null;

                var path = Path.Combine(installDir, InstanceMarkerName);
                if (!File.Exists(path)) return null;

                var marker = JsonConvert.DeserializeObject<InstanceMarker>(File.ReadAllText(path));
                return string.IsNullOrWhiteSpace(marker?.BaseExe) ? null : marker.BaseExe;
            }
            catch
            {
                return null;
            }
        }

        // BepInEx subfolders that are read-only at runtime and safe to share via junction.
        // patchers used to be one of them, and that made a patcher installed into one realm
        // land in the base install and load in EVERY realm (and a removal in one realm took it
        // from all of them). Patchers are mods, so since 1.2.15 every realm has its own copy.
        private static readonly string[] JunctionableBepInExDirs = { "core" };

        /// <summary>
        /// The ONLY top-level entries an isolated install skips. Everything else the base
        /// install carries is provisioned automatically, by design: this is a DENY-list, not
        /// an allow-list, so a game update that adds a folder (Valheim 1.0 added
        /// "Valheim_BurstDebugInformation_DoNotShip") or new Managed assemblies is picked up
        /// with no code change. Never turn this into an allow-list.
        /// </summary>
        private static readonly string[] SkippedTopLevelDirs =
        {
            InstancesRootName,      // never nest one instances root inside another
            ".git",
        };

        private readonly IApplicationLogger Logger;

        public InstallIsolationService(IApplicationLogger logger)
        {
            Logger = logger;
        }

        public IsolatedInstallResult ProvisionInstall(string baseExePath, string profileName, bool seedPluginsFromBase,
            string seedSourceBepInExDir = null)
        {
            if (string.IsNullOrWhiteSpace(baseExePath) || !File.Exists(baseExePath))
                throw new InvalidOperationException($"Base server .exe not found: {baseExePath ?? "<null>"}");

            var baseDir = Path.GetDirectoryName(baseExePath)
                ?? throw new InvalidOperationException("Could not resolve the base install directory.");
            var exeName = Path.GetFileName(baseExePath);

            var instancesRoot = GetInstancesRoot(baseDir);
            var installDir = MakeUniqueInstallDirectory(instancesRoot, profileName);
            Directory.CreateDirectory(installDir);

            var sameVolume = IsSameVolume(baseDir, installDir);
            Logger.Information("Provisioning isolated install for '{0}' at {1} (sameVolume={2}, seedPlugins={3}).",
                profileName, installDir, sameVolume, seedPluginsFromBase);

            try
            {
                foreach (var dir in Directory.EnumerateDirectories(baseDir))
                {
                    var name = new DirectoryInfo(dir).Name;
                    if (SkippedTopLevelDirs.Contains(name, StringComparer.OrdinalIgnoreCase))
                    {
                        Logger.Debug("Skipping top-level folder '{0}' while provisioning '{1}'.", name, profileName);
                        continue;
                    }

                    if (string.Equals(name, "BepInEx", StringComparison.OrdinalIgnoreCase))
                    {
                        ProvisionBepInEx(dir, Path.Combine(installDir, name), seedPluginsFromBase, sameVolume,
                            seedSourceBepInExDir);
                    }
                    else
                    {
                        // Everything else is bulky read-only game runtime and gets shared through a
                        // single directory junction: valheim_server_Data (Managed and all its
                        // assemblies included), MonoBleedingEdge, D3D12,
                        // Valheim_BurstDebugInformation_DoNotShip, and whatever a future update
                        // adds. Junctioning at DIRECTORY level is what makes that automatic.
                        CreateJunctionOrThrow(Path.Combine(installDir, name), dir);
                    }
                }

                // Every loose root file: the exe, its config, the doorstop files, and anything a
                // game update drops beside them. The one exception is BakaLoader's own
                // bookkeeping, which describes the install it sits in and belongs to no other.
                // Unlike the junctions above, these do NOT follow a later update by themselves:
                // Steam swaps a new file in under the old name and the hard link keeps the old
                // bytes. RefreshFromBase, run before every start, is what brings them along.
                foreach (var file in Directory.EnumerateFiles(baseDir))
                {
                    if (IsBookkeepingFile(file)) continue;
                    LinkOrCopyFile(file, Path.Combine(installDir, Path.GetFileName(file)), sameVolume);
                }

                // Which base this came from, written down while the answer is certain. Nothing
                // in the path records it, and in the shared fallback root nothing else can.
                StampInstance(installDir, baseExePath);

                var newExe = Path.Combine(installDir, exeName);
                if (!File.Exists(newExe))
                    throw new InvalidOperationException($"Provisioning finished but the server .exe is missing: {newExe}");

                Logger.Information("Isolated install ready: {0}", newExe);
                return new IsolatedInstallResult
                {
                    InstallDirectory = installDir,
                    ServerExePath = newExe,
                    UsedHardLinks = sameVolume,
                };
            }
            catch
            {
                // Roll back a partial install so a failed provision never leaves half-junctioned junk.
                TryRollback(installDir);
                throw;
            }
        }

        private void ProvisionBepInEx(string srcBep, string dstBep, bool seedPlugins, bool sameVolume,
            string seedSourceBepInExDir = null)
        {
            Directory.CreateDirectory(dstBep);

            // Mods/configs seed from the requested source (the ACTIVE server's BepInEx, which may
            // itself be an isolated install) when one is given; the read-only runtime dirs always
            // junction to the canonical base so no junction ever points at another junction.
            var seedBep = !string.IsNullOrWhiteSpace(seedSourceBepInExDir) && Directory.Exists(seedSourceBepInExDir)
                ? seedSourceBepInExDir
                : srcBep;

            foreach (var dir in Directory.EnumerateDirectories(srcBep))
            {
                var name = new DirectoryInfo(dir).Name;

                if (BaseInstallOnlyBepInExDirs.Contains(name, StringComparer.OrdinalIgnoreCase))
                {
                    // Bookkeeping about the base install's loader, exactly like the BepInEx
                    // marker file the loose-file loop below refuses to share.
                    continue;
                }

                if (JunctionableBepInExDirs.Contains(name, StringComparer.OrdinalIgnoreCase))
                {
                    // core is read-only BepInEx runtime: share via junction.
                    CreateJunctionOrThrow(Path.Combine(dstBep, name), dir);
                }
                else if (string.Equals(name, "patchers", StringComparison.OrdinalIgnoreCase))
                {
                    // A real copy, like plugins: a patcher a mod brings travels with the mods when
                    // the realm is seeded with them, and a realm that starts with no mods starts
                    // with what the base install carries, which is what the old junction showed it.
                    var seedSrc = Path.Combine(seedBep, "patchers");
                    CopyDirectory(seedPlugins && Directory.Exists(seedSrc) ? seedSrc : dir, Path.Combine(dstBep, "patchers"));
                }
                else if (string.Equals(name, "plugins", StringComparison.OrdinalIgnoreCase))
                {
                    var dst = Path.Combine(dstBep, "plugins");
                    var seedSrc = Path.Combine(seedBep, "plugins");
                    if (seedPlugins && Directory.Exists(seedSrc)) CopyDirectory(seedSrc, dst);
                    else Directory.CreateDirectory(dst);
                }
                else if (string.Equals(name, "cache", StringComparison.OrdinalIgnoreCase))
                {
                    // Assembly cache is keyed to the (per-server) plugin set: start fresh, never share.
                    Directory.CreateDirectory(Path.Combine(dstBep, "cache"));
                }
                else
                {
                    // config and any other subdir: real per-server copy, from the seed source
                    // when it carries the same subdir (mod configs travel with the mods).
                    var seedSrc = Path.Combine(seedBep, name);
                    CopyDirectory(Directory.Exists(seedSrc) ? seedSrc : dir, Path.Combine(dstBep, name));
                }
            }

            foreach (var file in Directory.EnumerateFiles(seedBep))
            {
                var fileName = Path.GetFileName(file);

                // BakaLoader's own notes about the base install are never shared: the loose-file
                // loop reaches the same root the marker file sits in.
                if (IsBookkeepingFile(file)) continue;

                // A file that DESCRIBES the install it sits in cannot travel with a copy of the
                // install. items.json names the mod set, so a realm with no mods must start with
                // no catalog and let the indexer write a real one at its first start; a realm
                // seeded WITH the mods still starts with no catalog, because the indexer writes
                // the one that matches what actually loaded.
                if (PerInstallLooseFileNames.Contains(fileName, StringComparer.OrdinalIgnoreCase))
                    continue;

                // Loose BepInEx files (doorstop logs, stray cfgs): copy so per-server edits don't bleed.
                File.Copy(file, Path.Combine(dstBep, fileName), overwrite: true);
            }
        }

        public IReadOnlyList<string> ManagedInstallDirectories(string baseExePath)
        {
            var found = new List<string>();
            if (string.IsNullOrWhiteSpace(baseExePath)) return found;

            try
            {
                var baseDir = Path.GetDirectoryName(Path.GetFullPath(baseExePath));
                if (string.IsNullOrWhiteSpace(baseDir)) return found;

                var baseFull = Path.GetFullPath(baseExePath);

                foreach (var root in CandidateInstancesRoots(baseDir))
                {
                    if (!Directory.Exists(root)) continue;

                    // The fallback root is shared by every base whose own parent was not
                    // writable, so an install under it has to SAY which base it came from.
                    var shared = IsFallbackRoot(root);

                    foreach (var dir in Directory.EnumerateDirectories(root))
                    {
                        // Only an install that carries the same executable came from this base.
                        var exe = Path.Combine(dir, Path.GetFileName(baseExePath));
                        if (!File.Exists(exe)) continue;

                        // In the shared root the file name proves nothing: every Valheim
                        // dedicated server is called valheim_server.exe. A stamped install
                        // that names ANOTHER base is that base's to link, never this one's.
                        // An unstamped one predates the stamp and keeps the older answer,
                        // because dropping it would leave it running vanilla with nothing
                        // saying so.
                        if (shared)
                        {
                            var stamped = RecordedBaseExe(dir);
                            if (!string.IsNullOrWhiteSpace(stamped)
                                && !string.Equals(stamped, baseFull, StringComparison.OrdinalIgnoreCase))
                                continue;
                        }

                        found.Add(dir);
                    }
                }
            }
            catch (Exception e)
            {
                Logger.Debug("Could not list isolated installs for {0}: {1}", baseExePath, e.Message);
            }

            return found;
        }

        /// <summary>
        /// Where an instances root may live: beside the base install, and the fallback under
        /// LocalApplicationData that <see cref="GetInstancesRoot"/> falls back to when the
        /// first is not writable. Both are looked at, because either may hold real installs.
        /// </summary>
        private static IEnumerable<string> CandidateInstancesRoots(string baseDir)
        {
            var parent = Directory.GetParent(baseDir)?.FullName;
            if (!string.IsNullOrWhiteSpace(parent))
            {
                yield return Path.Combine(parent, InstancesRootName);
            }

            yield return FallbackInstancesRoot;
        }

        /// <summary>True when a path names the shared LocalApplicationData instances root.</summary>
        public static bool IsFallbackRoot(string root)
        {
            if (string.IsNullOrWhiteSpace(root)) return false;

            try
            {
                return string.Equals(
                    Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar),
                    Path.GetFullPath(FallbackInstancesRoot).TrimEnd(Path.DirectorySeparatorChar),
                    StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return false;
            }
        }

        public bool EnsureSharedBepInEx(string baseExePath, string installDir)
        {
            if (string.IsNullOrWhiteSpace(baseExePath) || string.IsNullOrWhiteSpace(installDir)) return false;
            if (!Directory.Exists(installDir)) return false;

            var baseDir = Path.GetDirectoryName(Path.GetFullPath(baseExePath));
            if (string.IsNullOrWhiteSpace(baseDir)) return false;

            var srcBep = Path.Combine(baseDir, "BepInEx");
            if (!Directory.Exists(srcBep)) return false;

            var dstBep = Path.Combine(installDir, "BepInEx");
            var sameVolume = IsSameVolume(baseDir, installDir);
            var changed = false;

            Directory.CreateDirectory(dstBep);

            foreach (var name in JunctionableBepInExDirs)
            {
                var source = Path.Combine(srcBep, name);
                var destination = Path.Combine(dstBep, name);
                if (!Directory.Exists(source)) continue;
                if (Directory.Exists(destination)) continue;   // junction or real: never replaced

                CreateJunctionOrThrow(destination, source);
                changed = true;
            }

            foreach (var name in new[] { "plugins", "patchers", "config", "cache" })
            {
                var destination = Path.Combine(dstBep, name);
                if (Directory.Exists(destination)) continue;

                // config seeds from the base so the loader's own cfg is there, and patchers from
                // the base so the realm sees what the junction it used to get showed it, as its
                // own copy; plugins and the assembly cache are per server and start empty.
                var source = Path.Combine(srcBep, name);
                if ((string.Equals(name, "config", StringComparison.OrdinalIgnoreCase)
                        || string.Equals(name, "patchers", StringComparison.OrdinalIgnoreCase))
                    && Directory.Exists(source))
                    CopyDirectory(source, destination);
                else
                    Directory.CreateDirectory(destination);

                changed = true;
            }

            // The loose loader files beside the executable: winhttp.dll is the whole mechanism
            // on Windows, and an install without it starts vanilla no matter what BepInEx folder
            // it can see.
            foreach (var file in Directory.EnumerateFiles(baseDir))
            {
                // BakaLoader's own bookkeeping stays where it was written. The BepInEx note
                // describes the BASE install, and an instance hard-linked to it would answer
                // "is this install looked after" on behalf of a folder it is not.
                if (IsBookkeepingFile(file)) continue;

                var destination = Path.Combine(installDir, Path.GetFileName(file));
                if (File.Exists(destination)) continue;

                LinkOrCopyFile(file, destination, sameVolume);
                changed = true;
            }

            if (changed)
                Logger.Information("Shared the base install's BepInEx into {0}.", installDir);

            return changed;
        }

        // ------------------------------------------------------------------ following the base

        /// <summary>The marker an old file carries while it waits to be deleted after a swap.</summary>
        public const string AsideMarker = ".bakaold-";

        /// <summary>The marker a new file carries between landing in the folder and its swap.</summary>
        public const string IncomingMarker = ".bakanew-";

        /// <summary>
        /// Root files that are the host's own text and never overwritten, only added when the
        /// install has none: the doorstop config names the loader the host chose, and a start
        /// script is something people edit. Everything else in the root is the game's or the
        /// loader's and follows the base.
        /// </summary>
        private static bool IsHostKeptFile(string name)
        {
            if (string.Equals(name, BepInExDoorstop.FileName, StringComparison.OrdinalIgnoreCase)) return true;
            var extension = Path.GetExtension(name);
            return string.Equals(extension, ".bat", StringComparison.OrdinalIgnoreCase)
                || string.Equals(extension, ".cmd", StringComparison.OrdinalIgnoreCase)
                || string.Equals(extension, ".sh", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>The files Unity loads at start, which a start is refused over when stale.</summary>
        private static bool IsLoadedBinary(string name)
        {
            var extension = Path.GetExtension(name);
            return string.Equals(extension, ".exe", StringComparison.OrdinalIgnoreCase)
                || string.Equals(extension, ".dll", StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsSwapLeftover(string name) =>
            name.IndexOf(AsideMarker, StringComparison.OrdinalIgnoreCase) >= 0
            || name.IndexOf(IncomingMarker, StringComparison.OrdinalIgnoreCase) >= 0;

        /// <summary>
        /// Test seam: stands in for the volume check, so the copy path can be proved on a
        /// machine whose temp folder sits on one volume. Null asks the disk.
        /// </summary>
        internal bool? SameVolumeOverride { get; set; }

        /// <summary>
        /// Test seam: called with the file name after the old file has been moved aside and
        /// before the new one is moved in. A throw here is a swap that failed half way.
        /// </summary>
        internal Action<string> BeforeSwapIn { get; set; }

        private bool IsSameVolume(string a, string b) => SameVolumeOverride ?? SameVolume(a, b);

        public InstallRefreshResult RefreshFromBase(string installDir)
        {
            if (string.IsNullOrWhiteSpace(installDir) || !Directory.Exists(installDir))
            {
                Logger.Information("Not refreshing the server's own copy of the install at {0}: the folder is not there.",
                    installDir ?? "<null>");
                return InstallRefreshResult.Nothing;
            }

            // Only ever an install BakaLoader made. Whatever the note says, this never writes
            // into a folder that could be somebody's base install.
            if (!IsManagedInstallDirectory(installDir))
            {
                Logger.Information("Not refreshing {0}: it is not an install BakaLoader made for a server.", installDir);
                return InstallRefreshResult.Nothing;
            }

            string instDir;
            try
            {
                instDir = Path.GetFullPath(installDir).TrimEnd(Path.DirectorySeparatorChar);
            }
            catch (Exception e)
            {
                Logger.Information("Not refreshing {0}: {1}", installDir, e.Message);
                return InstallRefreshResult.Nothing;
            }

            // One answer to "which base", used for the swaps below and for the exe and dll check
            // after them, so a refused start never names a file measured against another install.
            var baseExe = ResolveBaseExe(instDir, out var fromFolders);
            if (baseExe == null) return InstallRefreshResult.Nothing;
            var baseDir = Path.GetDirectoryName(baseExe).TrimEnd(Path.DirectorySeparatorChar);

            // A copy made before the note existed gets one now, so the next read is cheap and the
            // shared fallback root can tell whose it is. StampInstance is best effort and a note
            // that could not be written changes nothing here.
            if (fromFolders && RecordedBaseExe(instDir) == null) StampInstance(instDir, baseExe);

            var sameVolume = IsSameVolume(baseDir, instDir);
            var refreshed = new List<string>();
            var linked = new List<string>();
            var failed = new List<InstallRefreshFailure>();

            // What an earlier pass could not delete: an old file a crash handler still held, or
            // a new one a pass that died never moved in. Best effort; the swaps below make their
            // own names and never depend on these being gone.
            foreach (var file in SafeFiles(instDir))
            {
                if (!IsSwapLeftover(Path.GetFileName(file))) continue;
                try { File.Delete(file); }
                catch (Exception e) { Logger.Debug("Could not delete the leftover {0}: {1}", file, e.Message); }
            }

            // A top level folder the base gained since the install was made gets the junction
            // ProvisionInstall would have given it. A folder the install already has is its own
            // business, junction or real, and BepInEx is never a junction.
            foreach (var dir in SafeDirectories(baseDir))
            {
                var name = Path.GetFileName(dir);
                if (SkippedTopLevelDirs.Contains(name, StringComparer.OrdinalIgnoreCase)) continue;
                if (string.Equals(name, "BepInEx", StringComparison.OrdinalIgnoreCase)) continue;

                var destination = Path.Combine(instDir, name);
                if (Directory.Exists(destination) || File.Exists(destination)) continue;

                try
                {
                    CreateJunctionOrThrow(destination, dir);
                    linked.Add(name);
                }
                catch (Exception e)
                {
                    failed.Add(new InstallRefreshFailure(name, e.Message));
                    Logger.Warning("Could not link the new game folder {0} into {1}: {2}", name, instDir, e.Message);
                }
            }

            var baseNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var file in SafeFiles(baseDir))
            {
                var name = Path.GetFileName(file);
                baseNames.Add(name);

                if (IsBookkeepingFile(file) || IsSwapLeftover(name)) continue;

                var destination = Path.Combine(instDir, name);
                if (Directory.Exists(destination)) continue;   // a folder by that name is not ours to replace

                var present = File.Exists(destination);
                if (present && IsHostKeptFile(name)) continue;
                if (present && SameContents(file, destination)) continue;

                var error = SwapIn(file, destination, sameVolume);
                if (error == null)
                {
                    refreshed.Add(name);
                }
                else
                {
                    failed.Add(new InstallRefreshFailure(name, error));
                    Logger.Warning("Could not refresh {0} in {1} from the base install: {2}", name, instDir, error);
                }
            }

            // A file the base no longer carries is left where it is: it may be the host's, and
            // a game update that drops one never needed it gone from a copy to start.
            var extra = SafeFiles(instDir)
                .Select(f => Path.GetFileName(f))
                .Where(n => !baseNames.Contains(n) && !IsBookkeepingFile(n) && !IsSwapLeftover(n))
                .ToList();
            if (extra.Count > 0)
                Logger.Debug("Left alone in {0}, not in the base install: {1}", instDir, string.Join(", ", extra));

            // Asked again rather than taken from the failures above, so the answer is what is on
            // disk now: an exe or dll that still differs is a start that dies inside Unity.
            var stillDifferent = new List<string>();
            foreach (var file in SafeFiles(baseDir))
            {
                var name = Path.GetFileName(file);
                if (IsBookkeepingFile(file) || IsSwapLeftover(name) || !IsLoadedBinary(name)) continue;

                var destination = Path.Combine(instDir, name);
                if (!File.Exists(destination) || !SameContents(file, destination)) stillDifferent.Add(name);
            }

            if (refreshed.Count > 0 || linked.Count > 0)
            {
                var named = refreshed.Concat(linked.Select(n => n + Path.DirectorySeparatorChar)).ToList();
                Logger.Information("Brought {0} file(s) in {1} in line with the base install {2}: {3}",
                    named.Count, instDir, baseDir, string.Join(", ", named));
            }

            return new InstallRefreshResult
            {
                BaseExe = Path.GetFullPath(baseExe),
                Refreshed = refreshed,
                Linked = linked,
                NotRefreshed = failed,
                StillDifferent = stillDifferent,
            };
        }

        /// <summary>
        /// The base server exe an isolated install follows, or null (with one line in the log
        /// saying why) when there is none to follow.
        /// <para>
        /// The base is where the install's game folders point. That is not a guess: the server
        /// reads its game data through those junctions, and the exe has to match the data it
        /// loads. Both of the owner's copies were made before the note existed and carry none,
        /// so the note cannot be the first answer. It is the answer only for an install with no
        /// junction at all, and when it disagrees with the junctions the junctions win.
        /// Junctions that point at two different installs, or at a folder with no server exe,
        /// leave nothing to follow, and so does a base inside an instances root: a copy is
        /// never a base, which is what keeps one copy from following another.
        /// </para>
        /// </summary>
        private string ResolveBaseExe(string instDir, out bool fromFolders)
        {
            fromFolders = false;
            var noted = RecordedBaseExe(instDir);

            var exeName = PathCheck.ServerExeName;
            try
            {
                var notedName = noted == null ? null : Path.GetFileName(noted);
                if (!string.IsNullOrWhiteSpace(notedName)) exeName = notedName;
            }
            catch { /* a note with a bad path names no exe; the usual name stands */ }

            var targets = new List<string>();
            foreach (var dir in SafeDirectories(instDir))
            {
                var name = Path.GetFileName(dir);

                // BepInEx is the install's own real folder, never a link to the base.
                if (string.Equals(name, "BepInEx", StringComparison.OrdinalIgnoreCase)) continue;

                try
                {
                    if (!new DirectoryInfo(dir).Attributes.HasFlag(FileAttributes.ReparsePoint)) continue;

                    var target = JunctionTarget(dir);
                    if (target == null)
                    {
                        Logger.Information("Not refreshing {0}: its folder {1} is a link whose target could not be read.",
                            instDir, name);
                        return null;
                    }
                    targets.Add(target);
                }
                catch (Exception e)
                {
                    Logger.Information("Not refreshing {0}: could not read where its folder {1} points: {2}",
                        instDir, name, e.Message);
                    return null;
                }
            }

            string baseExe;
            if (targets.Count == 0)
            {
                if (noted == null)
                {
                    Logger.Information(
                        "Not refreshing {0}: none of its game folders is linked to an install and it carries no note naming the install it was made from, so there is no base to follow.",
                        instDir);
                    return null;
                }

                if (!File.Exists(noted))
                {
                    Logger.Information("Not refreshing {0}: the install it was made from is gone ({1}).", instDir, noted);
                    return null;
                }

                try { baseExe = Path.GetFullPath(noted); }
                catch (Exception e)
                {
                    Logger.Information("Not refreshing {0}: {1}", instDir, e.Message);
                    return null;
                }
            }
            else
            {
                var parents = targets
                    .Select(t => Path.GetDirectoryName(t)?.TrimEnd(Path.DirectorySeparatorChar) ?? "")
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList();
                if (parents.Count != 1 || parents[0].Length == 0)
                {
                    Logger.Information(
                        "Not refreshing {0}: its game folders point at more than one install ({1}), so there is no one base to follow.",
                        instDir, string.Join(", ", parents));
                    return null;
                }

                var candidate = Path.Combine(parents[0], exeName);
                if (!File.Exists(candidate))
                {
                    Logger.Information(
                        "Not refreshing {0}: its game folders point at {1}, and there is no {2} there to follow.",
                        instDir, parents[0], exeName);
                    return null;
                }

                baseExe = candidate;
                fromFolders = true;
            }

            var baseDir = Path.GetDirectoryName(baseExe)?.TrimEnd(Path.DirectorySeparatorChar) ?? "";
            if (IsCopyOrUnderInstancesRoot(baseDir, instDir))
            {
                Logger.Information(
                    "Not refreshing {0}: the install it would follow ({1}) is this copy or another server's copy, never a base.",
                    instDir, baseDir);
                return null;
            }

            if (fromFolders && noted != null)
            {
                string notedDir = null;
                try { notedDir = Path.GetDirectoryName(Path.GetFullPath(noted))?.TrimEnd(Path.DirectorySeparatorChar); }
                catch { /* a note with a bad path disagrees with any folder */ }

                if (!string.Equals(notedDir, baseDir, StringComparison.OrdinalIgnoreCase))
                {
                    Logger.Warning(
                        "The server's own copy of the install at {0} carries a note naming {1} as its base, but its game folders point at {2}. Following {2}, because that is the game data the server loads.",
                        instDir, notedDir ?? noted, baseDir);
                }
            }

            return baseExe;
        }

        /// <summary>
        /// Where a junction (or a symbolic link) points, as a full path with no trailing
        /// separator, or null when it is not a link. A target that is gone is still answered:
        /// the link keeps the path, and the caller decides what a missing base means.
        /// </summary>
        internal static string JunctionTarget(string linkPath)
        {
            var target = new DirectoryInfo(linkPath).LinkTarget;
            if (string.IsNullOrWhiteSpace(target)) return null;

            // The reparse data stores an NT path; LinkTarget strips the prefix on the runtime
            // this builds for, and this keeps a prefix that slipped through from reading as a
            // different folder than the same path without it.
            if ((target.StartsWith(@"\??\", StringComparison.Ordinal) || target.StartsWith(@"\\?\", StringComparison.Ordinal))
                && target.Length > 6 && target[5] == ':')
            {
                target = target.Substring(4);
            }

            if (!Path.IsPathRooted(target))
                target = Path.Combine(Path.GetDirectoryName(linkPath) ?? "", target);

            return Path.GetFullPath(target).TrimEnd(Path.DirectorySeparatorChar);
        }

        /// <summary>
        /// Whether a would be base folder is the copy itself, inside it, or inside any instances
        /// root. Every one of those is a copy BakaLoader made, and a copy is never a base.
        /// </summary>
        private static bool IsCopyOrUnderInstancesRoot(string baseDir, string instDir)
        {
            if (string.IsNullOrWhiteSpace(baseDir)) return true;
            if (string.Equals(baseDir, instDir, StringComparison.OrdinalIgnoreCase)) return true;
            if (baseDir.StartsWith(instDir + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) return true;

            return baseDir
                .Split(new[] { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar }, StringSplitOptions.RemoveEmptyEntries)
                .Any(segment => string.Equals(segment, InstancesRootName, StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>
        /// Puts <paramref name="source"/> in place as <paramref name="destination"/>, or answers
        /// why it could not. The new file lands under a temp name first, the old one is moved
        /// aside, the new one is moved in, and only then is the old one deleted. A rename works
        /// on a file another process has loaded, where an overwrite does not; and a swap that
        /// fails half way puts the old file back, so the install never loses a file it had.
        /// </summary>
        private string SwapIn(string source, string destination, bool sameVolume)
        {
            var folder = Path.GetDirectoryName(destination);
            var name = Path.GetFileName(destination);
            var stamp = DateTime.UtcNow.ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture);

            var incoming = FreeName(Path.Combine(folder, name + IncomingMarker + stamp));
            try
            {
                LinkOrCopyFile(source, incoming, sameVolume);
            }
            catch (Exception e)
            {
                TryDeleteFile(incoming);
                return e.Message;
            }

            string aside = null;
            if (File.Exists(destination))
            {
                aside = FreeName(Path.Combine(folder, name + AsideMarker + stamp));
                try
                {
                    File.Move(destination, aside);
                }
                catch (Exception e)
                {
                    // Held without delete sharing: the old file never moved, so it is still
                    // there under its own name and only the new one has to go.
                    TryDeleteFile(incoming);
                    return e.Message;
                }
            }

            try
            {
                BeforeSwapIn?.Invoke(name);
                File.Move(incoming, destination);
            }
            catch (Exception e)
            {
                if (aside != null && !File.Exists(destination))
                {
                    try { File.Move(aside, destination); }
                    catch (Exception back)
                    {
                        Logger.Warning("Could not put {0} back after a failed refresh; the old file is {1}: {2}",
                            name, aside, back.Message);
                    }
                }

                TryDeleteFile(incoming);
                return e.Message;
            }

            // The old file can still be held open (a crash handler, a scanner). It is renamed out
            // of the way already, so it stays until the next refresh cleans it.
            if (aside != null) TryDeleteFile(aside);
            return null;
        }

        /// <summary>
        /// The rule for "this root file already matches the base": same length and same last
        /// write time is equal without reading (a hard link shares both, and a copy keeps the
        /// time), otherwise the bytes decide. A file that cannot be read is not proved equal.
        /// </summary>
        private static bool SameContents(string basePath, string instancePath)
        {
            try
            {
                // Built from the path on purpose: an entry from a folder listing carries the
                // size the directory remembered, which for a hard link can be an old one.
                var a = new FileInfo(basePath);
                var b = new FileInfo(instancePath);
                if (!a.Exists || !b.Exists) return false;
                if (a.Length != b.Length) return false;
                if (a.LastWriteTimeUtc == b.LastWriteTimeUtc) return true;

                const FileShare share = FileShare.ReadWrite | FileShare.Delete;
                using var left = new FileStream(basePath, FileMode.Open, FileAccess.Read, share, 1, FileOptions.SequentialScan);
                using var right = new FileStream(instancePath, FileMode.Open, FileAccess.Read, share, 1, FileOptions.SequentialScan);

                var bufferA = new byte[81920];
                var bufferB = new byte[81920];
                while (true)
                {
                    var readA = ReadFull(left, bufferA);
                    var readB = ReadFull(right, bufferB);
                    if (readA != readB) return false;
                    if (readA == 0) return true;
                    if (!bufferA.AsSpan(0, readA).SequenceEqual(bufferB.AsSpan(0, readB))) return false;
                }
            }
            catch
            {
                return false;
            }
        }

        private static int ReadFull(Stream stream, byte[] buffer)
        {
            var total = 0;
            while (total < buffer.Length)
            {
                var read = stream.Read(buffer, total, buffer.Length - total);
                if (read == 0) break;
                total += read;
            }
            return total;
        }

        /// <summary>The path itself when nothing is there, otherwise the first free "-n" after it.</summary>
        private static string FreeName(string path)
        {
            var candidate = path;
            for (var n = 2; File.Exists(candidate) || Directory.Exists(candidate); n++)
                candidate = path + "-" + n.ToString(CultureInfo.InvariantCulture);
            return candidate;
        }

        private void TryDeleteFile(string path)
        {
            try
            {
                if (File.Exists(path)) File.Delete(path);
            }
            catch (Exception e)
            {
                Logger.Debug("Could not delete {0}: {1}", path, e.Message);
            }
        }

        private List<string> SafeFiles(string dir)
        {
            try { return Directory.EnumerateFiles(dir).ToList(); }
            catch (Exception e)
            {
                Logger.Debug("Could not list the files in {0}: {1}", dir, e.Message);
                return new List<string>();
            }
        }

        private List<string> SafeDirectories(string dir)
        {
            try { return Directory.EnumerateDirectories(dir).ToList(); }
            catch (Exception e)
            {
                Logger.Debug("Could not list the folders in {0}: {1}", dir, e.Message);
                return new List<string>();
            }
        }

        public bool IsManagedInstall(string installDir) => IsManagedInstallDirectory(installDir);

        /// <summary>
        /// Whether <paramref name="installDir"/> is one BakaLoader made for a realm: its parent
        /// folder is the instances root. A question about the path alone, so a profile can be
        /// asked it while it is read from disk, with nothing on the disk opened.
        /// </summary>
        public static bool IsManagedInstallDirectory(string installDir)
        {
            if (string.IsNullOrWhiteSpace(installDir)) return false;

            try
            {
                var full = Path.GetFullPath(installDir).TrimEnd(Path.DirectorySeparatorChar);
                var parent = Directory.GetParent(full)?.Name;
                return string.Equals(parent, InstancesRootName, StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return false;
            }
        }

        /// <summary>
        /// The same question about a stored server exe path, resolved the way every reader of a
        /// stored path resolves it (a typed %USERPROFILE% is a place, not a folder name). Blank
        /// is the app wide exe, which is the base install and never a managed one.
        /// </summary>
        public static bool IsManagedInstallExe(string serverExePath)
        {
            if (string.IsNullOrWhiteSpace(serverExePath)) return false;
            try
            {
                return IsManagedInstallDirectory(Path.GetDirectoryName(PathCheck.Resolve(serverExePath)));
            }
            catch
            {
                return false;
            }
        }

        public void DeleteInstall(string installDir)
        {
            if (!IsManagedInstall(installDir))
                throw new InvalidOperationException(
                    $"Refusing to delete '{installDir}': not a BakaLoader-managed isolated install.");

            if (!Directory.Exists(installDir))
            {
                Logger.Warning("Isolated install already gone, nothing to delete: {0}", installDir);
                return;
            }

            Logger.Information("Deleting isolated install (junction-safe): {0}", installDir);
            DeleteTreeJunctionSafe(installDir);
        }

        /// <summary>
        /// Recursively deletes a directory tree WITHOUT ever following a reparse point. Any
        /// junction/symlink is unlinked (its link removed) rather than descended into, so shared
        /// game data behind a junction is never touched. This is the critical safety guarantee.
        /// </summary>
        private static void DeleteTreeJunctionSafe(string dir)
        {
            var di = new DirectoryInfo(dir);
            if (!di.Exists) return;

            // If the directory itself is a junction/symlink, just remove the link.
            if (di.Attributes.HasFlag(FileAttributes.ReparsePoint))
            {
                Directory.Delete(dir); // non-recursive: unlinks only, never follows the target
                return;
            }

            foreach (var sub in di.GetDirectories())
            {
                if (sub.Attributes.HasFlag(FileAttributes.ReparsePoint))
                {
                    Directory.Delete(sub.FullName); // unlink junction; do NOT recurse into shared data
                }
                else
                {
                    DeleteTreeJunctionSafe(sub.FullName);
                }
            }

            foreach (var file in di.GetFiles())
            {
                try { file.Attributes = FileAttributes.Normal; } catch { /* best effort */ }
                file.Delete();
            }

            Directory.Delete(dir); // now empty
        }

        private void TryRollback(string installDir)
        {
            try
            {
                if (Directory.Exists(installDir)) DeleteTreeJunctionSafe(installDir);
            }
            catch (Exception e)
            {
                Logger.Warning("Rollback of partial install '{0}' failed: {1}", installDir, e.Message);
            }
        }

        /// <summary>
        /// Resolves the instances root next to the base install (same volume, so hard-links work),
        /// falling back to LocalApplicationData if that location is not writable.
        /// </summary>
        private string GetInstancesRoot(string baseDir)
        {
            var parent = Directory.GetParent(baseDir)?.FullName;
            if (!string.IsNullOrWhiteSpace(parent))
            {
                // Belt-and-braces: a managed instance already lives at
                // "<root>/.bakaloader-instances/<name>". Provisioning from it must reuse
                // that root - never nest a second instances dir inside the first.
                var parentName = new DirectoryInfo(parent).Name;
                if (string.Equals(parentName, InstancesRootName, StringComparison.OrdinalIgnoreCase)
                    && TryEnsureWritableDirectory(parent))
                    return parent;

                var candidate = Path.Combine(parent, InstancesRootName);
                if (TryEnsureWritableDirectory(candidate)) return candidate;
            }

            var fallback = FallbackInstancesRoot;
            Directory.CreateDirectory(fallback);
            Logger.Information("Using fallback instances root (base parent not writable): {0}", fallback);
            return fallback;
        }

        private static bool TryEnsureWritableDirectory(string dir)
        {
            try
            {
                Directory.CreateDirectory(dir);
                var probe = Path.Combine(dir, ".writetest-" + Guid.NewGuid().ToString("N"));
                File.WriteAllText(probe, string.Empty);
                File.Delete(probe);
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static string MakeUniqueInstallDirectory(string instancesRoot, string profileName)
        {
            var safe = MakeSafeName(profileName);
            var candidate = Path.Combine(instancesRoot, safe);
            var n = 2;
            while (Directory.Exists(candidate) && Directory.EnumerateFileSystemEntries(candidate).Any())
            {
                candidate = Path.Combine(instancesRoot, $"{safe}-{n++}");
            }
            return candidate;
        }

        /// <summary>Sanitizes a profile name into a safe folder token (invalid chars → '_').</summary>
        public static string MakeSafeName(string profileName)
        {
            if (string.IsNullOrWhiteSpace(profileName)) return "server";
            var invalid = Path.GetInvalidFileNameChars();
            var cleaned = new string(profileName.Trim().Select(c => invalid.Contains(c) ? '_' : c).ToArray());
            cleaned = cleaned.Trim('.', ' ');
            return string.IsNullOrWhiteSpace(cleaned) ? "server" : cleaned;
        }

        private static bool SameVolume(string a, string b)
        {
            try
            {
                var ra = Path.GetPathRoot(Path.GetFullPath(a));
                var rb = Path.GetPathRoot(Path.GetFullPath(b));
                return string.Equals(ra, rb, StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return false;
            }
        }

        private void LinkOrCopyFile(string source, string dest, bool sameVolume)
        {
            if (sameVolume && CreateHardLink(dest, source, IntPtr.Zero)) return;

            // Cross-volume, or hard-link failed (e.g. read-only source): fall back to a plain copy.
            File.Copy(source, dest, overwrite: true);
        }

        /// <summary>
        /// Gives a realm its own patchers folder when it still has the junction to the base
        /// install that every realm was provisioned with before 1.2.15, and answers whether it
        /// changed anything.
        /// <para>
        /// Run at the moment something is about to write under <c>BepInEx/patchers</c> of a
        /// realm (an install, an update, a removal, a switch off or on), never on its own. The
        /// base's patchers are copied into a staging folder first; only then is the junction
        /// LINK removed (a non-recursive delete of a reparse point unlinks it and never reaches
        /// the files behind it, the same rule <see cref="DeleteTreeJunctionSafe"/> stands on) and
        /// the copy moved into its place. A copy that fails leaves the junction exactly as it
        /// was. A real folder, or no folder, is left alone: the base install's own patchers is a
        /// real folder and this never touches it.
        /// </para>
        /// </summary>
        public static bool EnsureOwnPatchersFolder(string bepInExRoot, IApplicationLogger logger)
        {
            if (string.IsNullOrWhiteSpace(bepInExRoot)) return false;

            var patchers = Path.Combine(bepInExRoot, "patchers");
            if (!BepInExService.IsReparsePoint(patchers)) return false;

            string target = null;
            try { target = new DirectoryInfo(patchers).LinkTarget; }
            catch (Exception e) { logger?.Debug("Could not read where {0} points: {1}", patchers, e.Message); }

            if (!string.IsNullOrWhiteSpace(target) && !Path.IsPathRooted(target))
                target = Path.GetFullPath(Path.Combine(bepInExRoot, target));

            var staging = Path.Combine(bepInExRoot, ".bakaloader-patchers-" + Guid.NewGuid().ToString("N"));
            try
            {
                if (!string.IsNullOrWhiteSpace(target) && Directory.Exists(target)) CopyDirectory(target, staging);
                else Directory.CreateDirectory(staging);
            }
            catch
            {
                try { if (Directory.Exists(staging)) Directory.Delete(staging, recursive: true); } catch { /* best effort */ }
                throw;
            }

            // Unlink only. The check is asked again right here, because a recursive delete of a
            // folder that is not a link would take real files with it.
            if (!BepInExService.IsReparsePoint(patchers))
            {
                try { Directory.Delete(staging, recursive: true); } catch { /* best effort */ }
                return false;
            }
            Directory.Delete(patchers);

            try
            {
                Directory.Move(staging, patchers);
            }
            catch
            {
                // Put the old link back rather than leave the realm with no patchers folder.
                if (!string.IsNullOrWhiteSpace(target) && !Directory.Exists(patchers))
                {
                    try { CreateJunctionOrThrow(patchers, target); } catch { /* the throw below says enough */ }
                }
                throw;
            }

            logger?.Information(
                "The patchers folder of {0} is now its own copy instead of a link to {1}, so a patcher installed there loads on that server only.",
                Path.GetDirectoryName(bepInExRoot) ?? bepInExRoot, target ?? "(nothing)");
            return true;
        }

        internal static void CreateJunctionOrThrow(string linkPath, string targetPath)
        {
            if (Directory.Exists(linkPath))
            {
                // A stale link from a previous attempt: unlink (never follow) before recreating.
                try { Directory.Delete(linkPath); } catch { /* best effort */ }
            }

            var psi = new ProcessStartInfo
            {
                FileName = "cmd.exe",
                Arguments = $"/c mklink /J \"{linkPath}\" \"{targetPath}\"",
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };

            using var proc = Process.Start(psi)
                ?? throw new InvalidOperationException("Failed to start cmd.exe for junction creation.");
            proc.WaitForExit(20000);

            // A junction is a directory carrying a reparse point; confirm both to be sure it took.
            var ok = proc.HasExited && proc.ExitCode == 0 && Directory.Exists(linkPath)
                     && new DirectoryInfo(linkPath).Attributes.HasFlag(FileAttributes.ReparsePoint);
            if (!ok)
            {
                var err = proc.HasExited ? proc.StandardError.ReadToEnd() : "timed out";
                throw new IOException($"Could not create junction '{linkPath}' -> '{targetPath}': {err}");
            }
        }

        private static void CopyDirectory(string sourceDir, string destinationDir)
        {
            Directory.CreateDirectory(destinationDir);

            foreach (var file in Directory.GetFiles(sourceDir))
            {
                File.Copy(file, Path.Combine(destinationDir, Path.GetFileName(file)), overwrite: true);
            }

            foreach (var dir in Directory.GetDirectories(sourceDir))
            {
                CopyDirectory(dir, Path.Combine(destinationDir, Path.GetFileName(dir)));
            }
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool CreateHardLink(string lpFileName, string lpExistingFileName, IntPtr lpSecurityAttributes);
    }
}
