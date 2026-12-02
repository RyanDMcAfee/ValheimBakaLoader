using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using ValheimBakaLoader.Tools.Models;

namespace ValheimBakaLoader.Tools
{
    /// <summary>Where one mod stands between a Gale profile and the server.</summary>
    public enum GaleDiffKind
    {
        /// <summary>In the profile, ticked there, not on the server.</summary>
        Add,

        /// <summary>In the profile, ticked there, on the server at a different version (higher or lower).</summary>
        Update,

        /// <summary>On the server at the profile's version. Nothing to do.</summary>
        Same,

        /// <summary>Would be an add or an update, but the host said no to it earlier.</summary>
        Unticked,

        /// <summary>The profile has it switched off, so it is skipped whatever the server has.</summary>
        Disabled,

        /// <summary>On the server only. Listed for information and never removed.</summary>
        NotInProfile,

        /// <summary>
        /// The modding framework itself (the BepInEx pack, or HookGenPatcher where the server
        /// keeps it among the patchers). Every Valheim profile carries the pack, but the server
        /// keeps it beside BepInEx, not as a mod, and the BepInEx row owns it. Listed for
        /// information, never offered for install and never counted as work.
        /// </summary>
        Framework,

        /// <summary>
        /// On the server at the feed's version, but the mod's files are not the same: a mod
        /// rebuilt without a new version number. Only a feed that reads the files says so (a
        /// test copy, by a hash of each mod's folder); a Gale profile carries versions only and
        /// never gives this. It is work, like an update, and the page shows it as one.
        /// </summary>
        Changed,

        /// <summary>
        /// On the server at a version ABOVE the one the feed pins, and the server's copy came
        /// from a zip on this PC or from Hexium (1.3.4, issue 36-6): a test build the host put
        /// in by hand on purpose. The follow would roll it back to the pin, so it is listed and
        /// left alone: never ticked, never counted as work, never written to the unticks. Once
        /// the pin reaches or passes the server's version the row is Same or Update again by
        /// itself, because nothing about it was stored.
        /// </summary>
        Kept,
    }

    /// <summary>One row of the comparison.</summary>
    public sealed class GaleDiffRow
    {
        /// <summary>"Namespace-Name" as the profile spells it, or the server's folder name for a server-only mod.</summary>
        public string Name { get; init; }

        public GaleDiffKind Kind { get; init; }

        /// <summary>The version the profile pins, or null for a server-only mod.</summary>
        public string ProfileVersion { get; init; }

        /// <summary>The version on the server, or null when the mod is not installed.</summary>
        public string ServerVersion { get; init; }

        /// <summary>True when the server has this mod at all.</summary>
        public bool Installed => ServerVersion != null;

        /// <summary>
        /// For an <see cref="GaleDiffKind.Unticked"/> row, what it would have been had the host
        /// not said no: <see cref="GaleDiffKind.Add"/> or <see cref="GaleDiffKind.Update"/>.
        /// The approval dialog lists unticked rows too, with the tick off, and needs to know
        /// which they are (<see cref="GaleDiffKind.Changed"/> too, from a test copy). Null on
        /// every other row.
        /// </summary>
        public GaleDiffKind? UntickedFrom { get; init; }

        /// <summary>
        /// True for an update that takes the server to an OLDER version than it has. The
        /// server follows the profile, so it is still an update, but the dialog can say so.
        /// </summary>
        public bool IsDowngrade { get; init; }

        /// <summary>
        /// For a <see cref="GaleDiffKind.Kept"/> row, where the server's copy came from: "local"
        /// for a zip on this PC, "hexium" for Hexium. Null on every other row.
        /// </summary>
        public string KeptFrom { get; init; }
    }

    /// <summary>The whole comparison, rows grouped by kind, and what the profile carried that could not be read.</summary>
    public sealed class GaleProfileDiffResult
    {
        public IReadOnlyList<GaleDiffRow> Rows { get; init; } = Array.Empty<GaleDiffRow>();

        /// <summary>The profile's updatedAt this comparison was made against.</summary>
        public string UpdatedAt { get; init; }

        /// <summary>
        /// How many manifest lines were skipped: no readable name, a name that is not
        /// "Namespace-Name", no readable version, no readable tick, or a second line for a
        /// name already read.
        /// </summary>
        public int Skipped { get; init; }

        public IEnumerable<GaleDiffRow> Of(GaleDiffKind kind) => Rows.Where(r => r.Kind == kind);

        public int AddCount => Of(GaleDiffKind.Add).Count();

        public int UpdateCount => Of(GaleDiffKind.Update).Count();

        public int ChangedCount => Of(GaleDiffKind.Changed).Count();

        /// <summary>True when there is something to install: at least one add, update or changed mod the host has not unticked.</summary>
        public bool HasWork => AddCount + UpdateCount + ChangedCount > 0;
    }

    /// <summary>
    /// The comparison between a Gale profile's manifest and the mods a server has installed.
    /// Pure: no disk, no network, no clock. The installed side is what
    /// <see cref="ModScanner"/> reports for each folder (its "Namespace-Name" and the
    /// manifest.json version), the same reading the Mods hall already makes.
    /// <para>
    /// Names compare without regard to case, because Thunderstore treats them that way and a
    /// folder made by hand may not match the case the profile uses. Versions compare by
    /// <see cref="SemVer"/>, so "1.2" on the server and 1.2.0 in the profile are the same.
    /// A server version nobody can read ("unknown", what a folder with no manifest.json gets)
    /// is never the same as a readable one, so that row is an update: the profile pins a
    /// version and the server cannot show it has it.
    /// </para>
    /// <para>
    /// A manifest line the reader could not make sense of is skipped and counted, never
    /// guessed at, a server-only mod is listed and never removed, and the framework is listed
    /// and left to the BepInEx row. Nothing in this class
    /// decides to remove anything; it has no row kind that means removal.
    /// </para>
    /// </summary>
    public static class GaleProfileDiff
    {
        // Thunderstore spells a namespace and a name in letters, digits and underscores, and
        // joins them with the one dash.
        private static readonly Regex FullName = new(@"^[A-Za-z0-9_]+-[A-Za-z0-9_]+\z", RegexOptions.CultureInvariant);

        /// <summary>The status line when the profile is for another game.</summary>
        public const string OtherGameSentence = "mods.gale.check.other_game";

        /// <summary>The longest game name put in the status line; a longer one is cut.</summary>
        internal const int MaxGameLength = 64;

        /// <summary>
        /// True when a profile's community is Valheim, in any case. A blank or missing one
        /// counts as Valheim, because a profile made before Gale wrote the field has none.
        /// </summary>
        public static bool IsValheim(string community) =>
            string.IsNullOrWhiteSpace(community)
            || string.Equals(community.Trim(), "valheim", StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// The check's answer as the page gets it. A readable profile for another game is turned
        /// into a refusal with <see cref="OtherGameSentence"/>, so it is never compared and never
        /// raises the row: its mods are not Valheim mods and installing them would break the
        /// server. Every other result is handed back as it came.
        /// </summary>
        public static GaleCheckResult RefuseOtherGame(GaleCheckResult result)
        {
            if (result?.Ok != true || IsValheim(result.Meta?.Community)) return result;

            var game = result.Meta.Community.Trim();
            if (game.Length > MaxGameLength) game = game.Substring(0, MaxGameLength);
            return new GaleCheckResult
            {
                Outcome = GaleCheckOutcome.OtherGame,
                SentenceId = OtherGameSentence,
                StatusCode = result.StatusCode,
                Game = game,
            };
        }

        /// <summary>True when a name is "Namespace-Name" as Thunderstore spells one.</summary>
        public static bool IsFullName(string name) => name != null && FullName.IsMatch(name);

        /// <summary>
        /// True when a name is one a local feed may list a mod by: a mod folder's own name, so
        /// one segment that Windows takes as a file name, with no step up, no slash and no
        /// space at either end. A mod made by hand often has no author in its folder name, and a
        /// test copy has to be able to hand that mod back too.
        /// </summary>
        public static bool IsLocalName(string name) =>
            !string.IsNullOrWhiteSpace(name)
            && name.Length <= 200
            && string.Equals(name.Trim(), name, StringComparison.Ordinal)
            && name != "." && name != ".."
            && name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0;

        /// <summary>
        /// True when a profile line is the framework rather than a mod. The mod scan never
        /// lists the BepInEx pack (<see cref="ModScanner.IsPluginsFrameworkFolder"/>), so it
        /// would read as an add on every check, and installing it as a mod would put it in the
        /// plugins folder, which the BepInEx row then moves out again. HookGenPatcher is the
        /// same when the scan has no copy of it: the server may keep it among the patchers,
        /// which the scan skips (<see cref="ModScanner.IsProtectedPatcher"/>). When the scan
        /// does list it, a host installed it into plugins as an ordinary mod, and it compares
        /// like one.
        /// </summary>
        public static bool IsFramework(string name, string serverVersion) =>
            ModScanner.IsPluginsFrameworkFolder(name)
            || (serverVersion == null && ModScanner.IsProtectedPatcher(name));

        /// <summary>The comparison against the mods a <see cref="ModScanner"/> scan returned.</summary>
        public static GaleProfileDiffResult Compare(
            GaleProfileMeta meta, IEnumerable<InstalledMod> installed, IEnumerable<string> unticked)
        {
            // A mod the host switched off (mods.disable) is still installed at its version: its
            // manifest is read like any other, so it compares as Same and the follow never
            // reinstalls it, which would also be the follow quietly overruling the host.
            var pairs = (installed ?? Enumerable.Empty<InstalledMod>())
                .Where(m => m != null)
                .Select(m => (Name: string.IsNullOrWhiteSpace(m.Author) ? m.ModName : m.FullName, Version: m.InstalledVersion,
                    Hash: (string)null, Source: m.InstalledSource));
            return Compare(meta, pairs, unticked);
        }

        /// <summary>
        /// The comparison itself, with the server's mods as name and version pairs.
        /// </summary>
        public static GaleProfileDiffResult Compare(
            GaleProfileMeta meta,
            IEnumerable<(string Name, string Version)> installed,
            IEnumerable<string> unticked)
        {
            var triples = (installed ?? Enumerable.Empty<(string, string)>())
                .Select(m => (m.Name, m.Version, (string)null));
            return Compare(meta, triples, unticked);
        }

        /// <summary>
        /// The comparison with a hash of each server mod's files beside its name and version.
        /// A hash only counts when the feed carries one for the same mod too, so against a Gale
        /// profile this is exactly the comparison without hashes.
        /// </summary>
        public static GaleProfileDiffResult Compare(
            GaleProfileMeta meta,
            IEnumerable<(string Name, string Version, string Hash)> installed,
            IEnumerable<string> unticked)
        {
            var quads = (installed ?? Enumerable.Empty<(string, string, string)>())
                .Select(m => (m.Item1, m.Item2, m.Item3, (string)null));
            return Compare(meta, quads, unticked);
        }

        /// <summary>
        /// The comparison with where each server copy came from beside its name, version and
        /// hash: the InstalledSource a scan reads off the copy's marker ("local", "hexium", or
        /// null for a Thunderstore copy). A copy from a zip or from Hexium that ranks above the
        /// feed's pin is <see cref="GaleDiffKind.Kept"/>.
        /// </summary>
        public static GaleProfileDiffResult Compare(
            GaleProfileMeta meta,
            IEnumerable<(string Name, string Version, string Hash, string Source)> installed,
            IEnumerable<string> unticked)
        {
            var server = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var serverHash = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var serverSource = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var serverOrder = new List<string>();
            foreach (var (name, version, hash, source) in installed ?? Enumerable.Empty<(string, string, string, string)>())
            {
                var n = name?.Trim();
                if (string.IsNullOrEmpty(n) || server.ContainsKey(n)) continue;
                // A folder with no version at all still has a version, it just cannot be read.
                server[n] = string.IsNullOrWhiteSpace(version) ? "unknown" : version.Trim();
                serverHash[n] = hash;
                serverSource[n] = source;
                serverOrder.Add(n);
            }

            // A local feed (a test copy) names its mods by folder and reads a version off a
            // manifest that may not be there, so its lines are taken on those terms.
            var local = meta?.LocalFeed == true;

            var saidNo = new HashSet<string>(
                (unticked ?? Enumerable.Empty<string>()).Where(u => !string.IsNullOrWhiteSpace(u)).Select(u => u.Trim()),
                StringComparer.OrdinalIgnoreCase);

            var rows = new List<GaleDiffRow>();
            var named = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var skipped = 0;

            foreach (var mod in meta?.Mods ?? Array.Empty<GaleProfileMod>())
            {
                var name = mod?.Name?.Trim();
                if (!(IsFullName(name) || (local && IsLocalName(name))))
                {
                    skipped++;
                    continue;
                }

                if (!named.Add(name))
                {
                    // The same mod twice in one manifest. The first line stands.
                    skipped++;
                    continue;
                }

                if (mod.Enabled == null || mod.Version == null || (!local && !SemVer.IsReadable(mod.Version)))
                {
                    // The name is real, so a server copy of it is not "not in profile"; but there
                    // is no version to pin or no tick to follow, so nothing is offered for it.
                    skipped++;
                    continue;
                }

                server.TryGetValue(name, out var serverVersion);

                if (IsFramework(name, serverVersion))
                {
                    rows.Add(new GaleDiffRow
                    {
                        Name = name, Kind = GaleDiffKind.Framework, ProfileVersion = mod.Version, ServerVersion = serverVersion,
                    });
                    continue;
                }

                if (mod.Enabled == false)
                {
                    rows.Add(new GaleDiffRow
                    {
                        Name = name, Kind = GaleDiffKind.Disabled, ProfileVersion = mod.Version, ServerVersion = serverVersion,
                    });
                    continue;
                }

                GaleDiffKind kind;
                var downgrade = false;
                var readable = SemVer.IsReadable(mod.Version) && SemVer.IsReadable(serverVersion);
                if (serverVersion == null)
                {
                    kind = GaleDiffKind.Add;
                }
                else if (readable
                    ? SemVer.Compare(mod.Version, serverVersion) == 0
                    // Only a local feed gets here with a version nobody can read: two folders
                    // that both say "unknown" are the same version, and their files decide.
                    : local && string.Equals(mod.Version.Trim(), serverVersion, StringComparison.OrdinalIgnoreCase))
                {
                    kind = GaleDiffKind.Same;
                }
                else
                {
                    kind = GaleDiffKind.Update;
                    downgrade = readable && SemVer.Compare(mod.Version, serverVersion) < 0;
                }

                // The same version with different files is a rebuilt mod. Both sides must carry a
                // hash, so a feed that has none (Gale's) never reaches this.
                if (kind == GaleDiffKind.Same
                    && mod.ContentHash != null
                    && serverHash.TryGetValue(name, out var hereHash) && hereHash != null
                    && !string.Equals(mod.ContentHash, hereHash, StringComparison.Ordinal))
                    kind = GaleDiffKind.Changed;

                // A copy the host put in from a zip or from Hexium, above the pin, is theirs to
                // keep: following the profile would roll a test build back to the release. Only a
                // real downgrade counts, and that needs a readable version on both sides, so an
                // unreadable one falls to the rules above. Asked before the unticks, so a row the
                // host once said no to is still shown as kept rather than as a refusal.
                var keptFrom = KeptSource(serverSource.TryGetValue(name, out var src) ? src : null);
                if (kind == GaleDiffKind.Update && downgrade && keptFrom != null)
                {
                    rows.Add(new GaleDiffRow
                    {
                        Name = name, Kind = GaleDiffKind.Kept, KeptFrom = keptFrom,
                        ProfileVersion = mod.Version, ServerVersion = serverVersion,
                    });
                    continue;
                }

                if (kind != GaleDiffKind.Same && saidNo.Contains(name))
                {
                    rows.Add(new GaleDiffRow
                    {
                        Name = name, Kind = GaleDiffKind.Unticked, UntickedFrom = kind,
                        ProfileVersion = mod.Version, ServerVersion = serverVersion, IsDowngrade = downgrade,
                    });
                    continue;
                }

                rows.Add(new GaleDiffRow
                {
                    Name = name, Kind = kind, ProfileVersion = mod.Version, ServerVersion = serverVersion, IsDowngrade = downgrade,
                });
            }

            foreach (var name in serverOrder)
            {
                if (named.Contains(name)) continue;
                rows.Add(new GaleDiffRow { Name = name, Kind = GaleDiffKind.NotInProfile, ServerVersion = server[name] });
            }

            return new GaleProfileDiffResult { Rows = rows, UpdatedAt = meta?.UpdatedAt, Skipped = skipped };
        }

        /// <summary>
        /// "local" or "hexium" for a copy that holds off Thunderstore, the same two that
        /// InstalledMod.HoldsOffThunderstore answers for, and null for anything else.
        /// </summary>
        private static string KeptSource(string source)
        {
            if (string.Equals(source, "local", StringComparison.OrdinalIgnoreCase)) return "local";
            if (string.Equals(source, "hexium", StringComparison.OrdinalIgnoreCase)) return "hexium";
            return null;
        }

        /// <summary>
        /// Whether the condition bar gets its "Gale profile changed" row: only when there is
        /// something to install, and only when the profile has moved since the host last
        /// approved or dismissed it. A profile that changed in a way that leaves this server
        /// with nothing to do (a mod it already has, a mod the host unticked) raises no row,
        /// and a dismissal holds until the profile's updatedAt moves again.
        /// </summary>
        public static bool IsDue(GaleProfileDiffResult diff, string lastUpdatedAt)
        {
            if (diff == null || !diff.HasWork) return false;
            return !string.Equals(diff.UpdatedAt?.Trim(), lastUpdatedAt?.Trim(), StringComparison.Ordinal);
        }
    }
}
