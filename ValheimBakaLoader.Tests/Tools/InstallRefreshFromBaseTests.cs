using Serilog.Events;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using ValheimBakaLoader.Tools;
using ValheimBakaLoader.Tools.Logging;
using Xunit;

namespace ValheimBakaLoader.Tests.Tools
{
    /// <summary>
    /// A server's own copy of the install follows its base after a game update.
    /// <para>
    /// The copy's folders are junctions and follow on their own. Its root files are hard
    /// links, and Steam replaces a file by writing a new one and swapping it in, which leaves
    /// the link holding the old bytes. On the owner's machine that left a realm on the old
    /// valheim_server.exe and UnityPlayer.dll against new game data, and every start died in
    /// its first second with "Invalid serialized file version". Every test here builds a fake
    /// base under a temp folder, provisions a real copy from it with the real ProvisionInstall,
    /// and looks at the real files afterwards.
    /// </para>
    /// </summary>
    public class InstallRefreshFromBaseTests : IDisposable
    {
        private readonly string Root = Path.Combine(Path.GetTempPath(), "vbl-refresh-" + Guid.NewGuid().ToString("N"));
        private readonly string BaseDir;
        private readonly string BaseExe;
        private readonly Remembering Log = new();
        private readonly InstallIsolationService Service;

        private static readonly string[] BaseFiles =
        {
            "valheim_server.exe", "UnityPlayer.dll", "steam_api64.dll", "UnityCrashHandler64.exe",
            "doorstop_config.ini", "start_headless_server.bat", "steam_appid.txt",
        };

        public InstallRefreshFromBaseTests()
        {
            // <root>/common/Valheim dedicated server/valheim_server.exe, so the instances root the
            // service picks (<root>/common/.bakaloader-instances) is a real sibling on the same volume.
            BaseDir = Path.Combine(Root, "common", "Valheim dedicated server");
            BaseExe = Path.Combine(BaseDir, "valheim_server.exe");
            Service = new InstallIsolationService(Log);

            Directory.CreateDirectory(Path.Combine(BaseDir, "valheim_server_Data"));
            File.WriteAllText(Path.Combine(BaseDir, "valheim_server_Data", "globalgamemanagers"), "data 6000.0.75f1");
            Directory.CreateDirectory(Path.Combine(BaseDir, "MonoBleedingEdge"));
            File.WriteAllText(Path.Combine(BaseDir, "MonoBleedingEdge", "mono.dll"), "mono");
            Directory.CreateDirectory(Path.Combine(BaseDir, "BepInEx", "core"));
            File.WriteAllText(Path.Combine(BaseDir, "BepInEx", "core", "BepInEx.dll"), "core");
            Directory.CreateDirectory(Path.Combine(BaseDir, "BepInEx", "plugins"));
            Directory.CreateDirectory(Path.Combine(BaseDir, "BepInEx", "config"));

            File.WriteAllText(BaseExe, "server exe built for 6000.0.75f1");
            File.WriteAllText(Path.Combine(BaseDir, "UnityPlayer.dll"), "player 6000.0.75f1");
            File.WriteAllText(Path.Combine(BaseDir, "steam_api64.dll"), "steam api june");
            File.WriteAllText(Path.Combine(BaseDir, "UnityCrashHandler64.exe"), "crash handler 75");
            File.WriteAllText(Path.Combine(BaseDir, "doorstop_config.ini"), "[General]\nenabled=true\n");
            File.WriteAllText(Path.Combine(BaseDir, "start_headless_server.bat"), "@echo the base script\n");
            File.WriteAllText(Path.Combine(BaseDir, "steam_appid.txt"), "892970\n");
            // BakaLoader's own note about the base install's loader: never shared.
            File.WriteAllText(Path.Combine(BaseDir, BepInExMarkerFile.FileName), "{\"about\":\"the base\"}");
        }

        public void Dispose()
        {
            try { DeleteTree(Root); } catch { /* best effort */ }
            GC.SuppressFinalize(this);
        }

        // ---------------------------------------------------------------- 1. the Steam update

        [Fact]
        public void A_steam_update_that_breaks_the_hard_links_is_followed()
        {
            if (!JunctionsWork()) return;
            var install = Provision("Second Sunset");

            SteamReplace("UnityPlayer.dll", "player 6000.0.85f2, a little longer");
            SteamReplace("valheim_server.exe", "server exe built for 6000.0.85f2");

            // The bug, reproduced: the copy still holds the old bytes under both names. If
            // provisioning ever stops using links that Steam's swap breaks, this stops holding.
            Assert.Equal("player 6000.0.75f1", Read(install, "UnityPlayer.dll"));
            Assert.Equal("server exe built for 6000.0.75f1", Read(install, "valheim_server.exe"));

            var result = Service.RefreshFromBase(install);

            Assert.False(result.NothingToDo);
            Assert.Contains("UnityPlayer.dll", result.Refreshed);
            Assert.Contains("valheim_server.exe", result.Refreshed);
            Assert.Empty(result.NotRefreshed);
            Assert.Empty(result.StillDifferent);
            AssertRootMatchesBase(install);

            // E10: one line naming the count and the files.
            Assert.Equal(1, Log.Count(LogEventLevel.Information, "in line with the base install"));
            Assert.Contains(Log.Lines, l => l.Text.Contains("UnityPlayer.dll") && l.Text.Contains("valheim_server.exe")
                && l.Text.Contains("2 file(s)"));
        }

        // ---------------------------------------------------------------- 2. twice

        [Fact]
        public void A_second_refresh_changes_nothing_and_writes_nothing()
        {
            if (!JunctionsWork()) return;
            var install = Provision("Twice");
            SteamReplace("UnityPlayer.dll", "player 85");
            SteamReplace("valheim_server.exe", "exe 85");
            Service.RefreshFromBase(install);

            var before = Snapshot(install);
            var lines = Log.Lines.Count;

            var again = Service.RefreshFromBase(install);

            Assert.Empty(again.Refreshed);
            Assert.Empty(again.Linked);
            Assert.False(again.Changed);
            Assert.Empty(again.StillDifferent);
            Assert.Equal(before, Snapshot(install));
            Assert.DoesNotContain(Directory.EnumerateFiles(install), f => IsLeftover(f));
            // Nothing changed, so nothing was said above Debug.
            Assert.DoesNotContain(Log.Lines.Skip(lines), l => l.Level >= LogEventLevel.Information);
        }

        // ---------------------------------------------------------------- 3. held files

        [Fact]
        public void A_stale_file_held_the_way_a_loaded_image_is_held_still_lands()
        {
            if (!JunctionsWork()) return;
            var install = Provision("Held Loaded");
            SteamReplace("UnityPlayer.dll", "player 85, the new one");

            var target = Path.Combine(install, "UnityPlayer.dll");
            using (new FileStream(target, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete))
            {
                var result = Service.RefreshFromBase(install);

                Assert.Contains("UnityPlayer.dll", result.Refreshed);
                Assert.Empty(result.StillDifferent);
                Assert.Equal("player 85, the new one", Read(install, "UnityPlayer.dll"));
            }

            // Once the holder lets go, the old file renamed aside is gone too.
            Assert.DoesNotContain(Directory.EnumerateFiles(install), f => IsLeftover(f));
        }

        [Fact]
        public void A_stale_file_held_with_no_sharing_is_reported_and_kept_under_its_own_name()
        {
            if (!JunctionsWork()) return;
            var install = Provision("Held Tight");
            SteamReplace("UnityPlayer.dll", "player 85, which is longer than the old one");

            var target = Path.Combine(install, "UnityPlayer.dll");
            InstallRefreshResult result;
            using (new FileStream(target, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                result = Service.RefreshFromBase(install);

                Assert.True(File.Exists(target));
                Assert.DoesNotContain(Directory.EnumerateFiles(install), f => IsLeftover(f));
            }

            Assert.Contains(result.NotRefreshed, f => f.Name == "UnityPlayer.dll");
            Assert.Equal(new[] { "UnityPlayer.dll" }, result.StillDifferent);
            Assert.Equal("player 6000.0.75f1", Read(install, "UnityPlayer.dll"));
            Assert.Equal(1, Log.Count(LogEventLevel.Warning, "UnityPlayer.dll"));
        }

        // ---------------------------------------------------------------- 4. the host's files

        [Fact]
        public void The_hosts_own_doorstop_config_and_start_script_are_never_overwritten_only_added_back()
        {
            if (!JunctionsWork()) return;
            var install = Provision("Host Edits");

            // An editor saves by writing a new file and swapping it in, which breaks the link.
            SaveReplace(Path.Combine(install, "doorstop_config.ini"), "[General]\nenabled=false\n");
            SaveReplace(Path.Combine(install, "start_headless_server.bat"), "@echo the host's own script\n");

            var result = Service.RefreshFromBase(install);

            Assert.DoesNotContain("doorstop_config.ini", result.Refreshed);
            Assert.DoesNotContain("start_headless_server.bat", result.Refreshed);
            Assert.Equal("[General]\nenabled=false\n", Read(install, "doorstop_config.ini"));
            Assert.Equal("@echo the host's own script\n", Read(install, "start_headless_server.bat"));

            File.Delete(Path.Combine(install, "doorstop_config.ini"));
            File.Delete(Path.Combine(install, "start_headless_server.bat"));

            var added = Service.RefreshFromBase(install);

            Assert.Contains("doorstop_config.ini", added.Refreshed);
            Assert.Contains("start_headless_server.bat", added.Refreshed);
            Assert.Equal("[General]\nenabled=true\n", Read(install, "doorstop_config.ini"));
            Assert.Equal("@echo the base script\n", Read(install, "start_headless_server.bat"));
        }

        // ---------------------------------------------------------------- 5. bookkeeping

        [Fact]
        public void Bookkeeping_files_never_travel_and_the_stamp_is_unchanged()
        {
            if (!JunctionsWork()) return;
            var install = Provision("Bookkeeping");
            var stamp = Path.Combine(install, InstallIsolationService.InstanceMarkerName);
            var stampBefore = File.ReadAllBytes(stamp);

            // A base that somehow carries an instance note of its own must not hand it over.
            File.WriteAllText(Path.Combine(BaseDir, InstallIsolationService.InstanceMarkerName), "{\"baseExe\":\"elsewhere\"}");
            SteamReplace("UnityPlayer.dll", "player 85");

            var result = Service.RefreshFromBase(install);

            Assert.Contains("UnityPlayer.dll", result.Refreshed);
            Assert.False(File.Exists(Path.Combine(install, BepInExMarkerFile.FileName)));
            Assert.Equal(stampBefore, File.ReadAllBytes(stamp));
            Assert.DoesNotContain(BepInExMarkerFile.FileName, result.Refreshed);
            Assert.DoesNotContain(InstallIsolationService.InstanceMarkerName, result.Refreshed);
        }

        // ---------------------------------------------------------------- 6. same bytes, other date

        [Fact]
        public void Same_bytes_with_another_date_are_equal_and_never_rewritten()
        {
            if (!JunctionsWork()) return;
            var install = Provision("Other Date");
            var appId = Path.Combine(install, "steam_appid.txt");

            // Its own file now (the link is broken), same seven bytes, an older date.
            SaveReplace(appId, "892970\n");
            var old = new DateTime(2025, 6, 1, 12, 0, 0, DateTimeKind.Utc);
            File.SetLastWriteTimeUtc(appId, old);

            var result = Service.RefreshFromBase(install);

            Assert.DoesNotContain("steam_appid.txt", result.Refreshed);
            Assert.Equal(old, File.GetLastWriteTimeUtc(appId));
            Assert.False(result.Changed);
        }

        // ---------------------------------------------------------------- 7. another volume

        [Fact]
        public void The_copy_path_gives_the_same_result_and_reads_as_equal_next_time()
        {
            if (!JunctionsWork()) return;
            Service.SameVolumeOverride = false;   // as if the copy sat on another drive
            var install = Provision("Other Drive");

            SteamReplace("UnityPlayer.dll", "player 85 over a copy");
            SteamReplace("valheim_server.exe", "exe 85 over a copy");

            var result = Service.RefreshFromBase(install);
            Assert.Contains("UnityPlayer.dll", result.Refreshed);
            Assert.Contains("valheim_server.exe", result.Refreshed);
            AssertRootMatchesBase(install);

            // The next pass reads the copies as equal (a copy keeps the time) and writes nothing.
            var before = Snapshot(install);
            var again = Service.RefreshFromBase(install);
            Assert.False(again.Changed);
            Assert.Empty(again.StillDifferent);
            Assert.Equal(before, Snapshot(install));

            // A copy, not a link: writing the base in place does not reach it.
            File.WriteAllText(Path.Combine(BaseDir, "steam_api64.dll"), "steam api december");
            Assert.Equal("steam api june", Read(install, "steam_api64.dll"));
        }

        // ---------------------------------------------------------------- 8. folders

        [Fact]
        public void A_new_game_folder_gets_a_junction_and_folders_the_copy_has_are_left_alone()
        {
            if (!JunctionsWork()) return;
            var install = Provision("New Folder");

            Directory.CreateDirectory(Path.Combine(BaseDir, "Valheim_BurstDebugInformation_DoNotShip"));
            File.WriteAllText(Path.Combine(BaseDir, "Valheim_BurstDebugInformation_DoNotShip", "lib_burst.txt"), "burst");
            Directory.CreateDirectory(Path.Combine(BaseDir, "D3D12"));
            Directory.CreateDirectory(Path.Combine(install, "D3D12"));
            File.WriteAllText(Path.Combine(install, "D3D12", "own.txt"), "the copy's own");

            // A copy whose BepInEx folder went missing gets it back from EnsureSharedBepInEx,
            // never as a junction to the base's whole BepInEx from here.
            DeleteTree(Path.Combine(install, "BepInEx"));

            var result = Service.RefreshFromBase(install);

            Assert.Contains("Valheim_BurstDebugInformation_DoNotShip", result.Linked);
            var burst = new DirectoryInfo(Path.Combine(install, "Valheim_BurstDebugInformation_DoNotShip"));
            Assert.True(burst.Attributes.HasFlag(FileAttributes.ReparsePoint));
            Assert.Equal("burst", File.ReadAllText(Path.Combine(burst.FullName, "lib_burst.txt")));

            var own = new DirectoryInfo(Path.Combine(install, "D3D12"));
            Assert.False(own.Attributes.HasFlag(FileAttributes.ReparsePoint));
            Assert.Equal("the copy's own", File.ReadAllText(Path.Combine(own.FullName, "own.txt")));

            Assert.DoesNotContain("BepInEx", result.Linked);
            Assert.False(Directory.Exists(Path.Combine(install, "BepInEx")));
        }

        // ---------------------------------------------------------------- 9. dropped by the base

        [Fact]
        public void A_file_the_base_dropped_stays_in_the_copy()
        {
            if (!JunctionsWork()) return;
            var install = Provision("Dropped");
            File.Delete(Path.Combine(BaseDir, "steam_api64.dll"));

            var result = Service.RefreshFromBase(install);

            Assert.True(File.Exists(Path.Combine(install, "steam_api64.dll")));
            Assert.Empty(result.StillDifferent);
            Assert.False(result.Changed);
            Assert.Contains(Log.Lines, l => l.Level == LogEventLevel.Debug && l.Text.Contains("steam_api64.dll"));
        }

        // ---------------------------------------------------------------- 10. nothing to follow

        // B5 asked a copy with no note for nothing and a copy whose note named a gone base for
        // nothing, junctions or not. Since B5b the folders a copy's junctions point at are its
        // base, so both of those now hold only for a copy with no junction at all; the copy
        // that has them is the owner's case below.
        [Fact]
        public void A_copy_with_no_note_and_no_junctions_follows_nothing_and_writes_nothing()
        {
            if (!JunctionsWork()) return;
            var install = Provision("No Note");
            File.Delete(Path.Combine(install, InstallIsolationService.InstanceMarkerName));
            UnlinkFolders(install);
            SteamReplace("UnityPlayer.dll", "player 85");
            var before = Snapshot(install);

            var result = Service.RefreshFromBase(install);

            Assert.True(result.NothingToDo);
            Assert.Equal(before, Snapshot(install));
            Assert.Equal("player 6000.0.75f1", Read(install, "UnityPlayer.dll"));
            Assert.Equal(1, Log.Count(LogEventLevel.Information, "no note naming the install it was made from"));
        }

        [Fact]
        public void A_note_naming_a_base_that_is_gone_follows_nothing_when_no_folder_is_a_junction()
        {
            if (!JunctionsWork()) return;
            var install = Provision("Gone Base");
            File.WriteAllText(Path.Combine(install, InstallIsolationService.InstanceMarkerName),
                "{\"schema\":1,\"baseExe\":\"" + Path.Combine(Root, "gone", "valheim_server.exe").Replace("\\", "\\\\") + "\"}");
            UnlinkFolders(install);
            SteamReplace("UnityPlayer.dll", "player 85");
            var before = Snapshot(install);

            var result = Service.RefreshFromBase(install);

            Assert.True(result.NothingToDo);
            Assert.Equal(before, Snapshot(install));
        }

        // ---------------------------------------------------------------- B5b. the junctions name the base

        /// <summary>
        /// The owner's machine on 2026-12-12: both server copies, the one that crashed included,
        /// were made before the note existed. Their junctions still say where the game data
        /// comes from, and the exe has to match the data it loads.
        /// </summary>
        [Fact]
        public void A_copy_made_before_the_note_existed_follows_the_base_its_folders_point_at()
        {
            if (!JunctionsWork()) return;
            var made = Service.ProvisionInstall(BaseExe, "Second Sunset", seedPluginsFromBase: false);
            var install = made.InstallDirectory;
            Assert.True(made.UsedHardLinks);

            // Real hard links, which is what Steam's swap breaks: a write in place shows through
            // both names, where a copy would keep its own bytes.
            using (var stream = new FileStream(Path.Combine(BaseDir, "steam_api64.dll"), FileMode.Open, FileAccess.Write))
                stream.WriteByte((byte)'S');
            Assert.Equal("Steam api june", Read(install, "steam_api64.dll"));
            Assert.True(new DirectoryInfo(Path.Combine(install, "valheim_server_Data")).Attributes.HasFlag(FileAttributes.ReparsePoint));
            var note = Path.Combine(install, InstallIsolationService.InstanceMarkerName);
            File.Delete(note);

            SteamReplace("UnityPlayer.dll", "player 6000.0.85f2, a little longer");
            SteamReplace("valheim_server.exe", "server exe built for 6000.0.85f2");
            SteamReplace("steam_api64.dll", "steam api december, longer");

            // Stale, exactly as the owner's copy was.
            Assert.Equal("player 6000.0.75f1", Read(install, "UnityPlayer.dll"));
            Assert.Equal("server exe built for 6000.0.75f1", Read(install, "valheim_server.exe"));
            Assert.Null(InstallIsolationService.RecordedBaseExe(install));

            var result = Service.RefreshFromBase(install);

            Assert.False(result.NothingToDo);
            Assert.Contains("UnityPlayer.dll", result.Refreshed);
            Assert.Contains("valheim_server.exe", result.Refreshed);
            Assert.Contains("steam_api64.dll", result.Refreshed);
            Assert.Empty(result.NotRefreshed);
            Assert.Empty(result.StillDifferent);
            AssertRootMatchesBase(install);
            Assert.Equal(Path.GetFullPath(BaseExe), result.BaseExe, ignoreCase: true);

            // The note is back, naming that base, and written once.
            Assert.Equal(Path.GetFullPath(BaseExe), InstallIsolationService.RecordedBaseExe(install), ignoreCase: true);
            var stamped = new FileInfo(note).LastWriteTimeUtc;
            var before = Snapshot(install);
            var again = Service.RefreshFromBase(install);
            Assert.False(again.Changed);
            Assert.Equal(before, Snapshot(install));
            Assert.Equal(stamped, new FileInfo(note).LastWriteTimeUtc);
            Assert.Empty(Log.Lines.Where(l => l.Level == LogEventLevel.Warning));
        }

        [Fact]
        public void A_note_and_folders_that_disagree_follow_the_folders_with_one_warning()
        {
            if (!JunctionsWork()) return;
            var install = Provision("Two Bases");
            var otherExe = MakeBase(Path.Combine(Root, "other", "Valheim A"), "server exe of base A");
            File.WriteAllText(Path.Combine(install, InstallIsolationService.InstanceMarkerName),
                "{\"schema\":1,\"baseExe\":\"" + otherExe.Replace("\\", "\\\\") + "\"}");

            SteamReplace("UnityPlayer.dll", "player 85 of base B");
            SteamReplace("valheim_server.exe", "server exe 85 of base B");

            var result = Service.RefreshFromBase(install);

            Assert.False(result.NothingToDo);
            Assert.Empty(result.StillDifferent);
            AssertRootMatchesBase(install);
            Assert.Equal("server exe 85 of base B", Read(install, "valheim_server.exe"));
            Assert.Equal(Path.GetFullPath(BaseExe), result.BaseExe, ignoreCase: true);

            var warnings = Log.Lines.Where(l => l.Level == LogEventLevel.Warning).ToList();
            Assert.Single(warnings);
            Assert.Contains(Path.GetDirectoryName(otherExe), warnings[0].Text, StringComparison.OrdinalIgnoreCase);
            Assert.Contains(BaseDir, warnings[0].Text, StringComparison.OrdinalIgnoreCase);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void Folders_that_point_at_two_installs_follow_nothing(bool withNote)
        {
            if (!JunctionsWork()) return;
            var install = Provision("Split" + (withNote ? " Noted" : ""));
            if (!withNote) File.Delete(Path.Combine(install, InstallIsolationService.InstanceMarkerName));
            var otherExe = MakeBase(Path.Combine(Root, "other", "Valheim C"), "server exe of base C");
            Relink(install, "MonoBleedingEdge", Path.Combine(Path.GetDirectoryName(otherExe), "MonoBleedingEdge"));
            SteamReplace("UnityPlayer.dll", "player 85");
            var before = Snapshot(install);

            var result = Service.RefreshFromBase(install);

            Assert.True(result.NothingToDo);
            Assert.Equal(before, Snapshot(install));
            Assert.Equal("player 6000.0.75f1", Read(install, "UnityPlayer.dll"));
            Assert.Equal(1, Log.Count(LogEventLevel.Information, "Not refreshing"));
        }

        [Fact]
        public void Folders_that_point_at_a_folder_with_no_server_exe_follow_nothing()
        {
            if (!JunctionsWork()) return;
            var install = Provision("Data Only");
            File.Delete(Path.Combine(install, InstallIsolationService.InstanceMarkerName));
            var dataOnly = Path.Combine(Root, "other", "Data Only");
            var otherExe = MakeBase(dataOnly, "an exe that will go");
            File.Move(otherExe, Path.Combine(dataOnly, "valheim_server_old.exe"));
            Relink(install, "valheim_server_Data", Path.Combine(dataOnly, "valheim_server_Data"));
            Relink(install, "MonoBleedingEdge", Path.Combine(dataOnly, "MonoBleedingEdge"));
            var before = Snapshot(install);

            var result = Service.RefreshFromBase(install);

            Assert.True(result.NothingToDo);
            Assert.Equal(before, Snapshot(install));
            Assert.Equal(1, Log.Count(LogEventLevel.Information, "Not refreshing"));
        }

        [Fact]
        public void Folders_that_point_at_an_uninstalled_base_follow_nothing_and_throw_nothing()
        {
            if (!JunctionsWork()) return;
            var install = Provision("Uninstalled");
            File.Delete(Path.Combine(install, InstallIsolationService.InstanceMarkerName));
            Directory.Move(BaseDir, Path.Combine(Root, "moved away"));
            var before = Snapshot(install);

            var result = Service.RefreshFromBase(install);

            Assert.True(result.NothingToDo);
            Assert.Equal(before, Snapshot(install));
            Assert.Equal(1, Log.Count(LogEventLevel.Information, "Not refreshing"));
        }

        /// <summary>
        /// A copy whose folders point into another copy is never followed, even when that copy
        /// holds a server exe: an instances root never holds a base, so nothing chains.
        /// </summary>
        [Fact]
        public void Folders_that_point_into_another_copy_follow_nothing()
        {
            if (!JunctionsWork()) return;
            var first = Provision("First Copy");
            var second = Provision("Second Copy");
            File.Delete(Path.Combine(second, InstallIsolationService.InstanceMarkerName));
            UnlinkFolders(first);
            Relink(second, "valheim_server_Data", Path.Combine(first, "valheim_server_Data"));
            Relink(second, "MonoBleedingEdge", Path.Combine(first, "MonoBleedingEdge"));
            File.WriteAllText(Path.Combine(first, "UnityPlayer.dll.new"), "player of the first copy, longer");
            File.Delete(Path.Combine(first, "UnityPlayer.dll"));
            File.Move(Path.Combine(first, "UnityPlayer.dll.new"), Path.Combine(first, "UnityPlayer.dll"));
            var before = Snapshot(second);

            var result = Service.RefreshFromBase(second);

            Assert.True(result.NothingToDo);
            Assert.Equal(before, Snapshot(second));
            Assert.Equal(1, Log.Count(LogEventLevel.Information, "Not refreshing"));
        }

        /// <summary>
        /// F1: DirectoryInfo.LinkTarget on this runtime reads a junction the service made, as
        /// the plain path it was made with, outside ASCII too, and a junction whose target is
        /// gone still answers that path rather than throwing.
        /// </summary>
        [Fact]
        public void A_junction_the_service_made_is_read_back_as_its_target()
        {
            if (!JunctionsWork()) return;
            var target = Path.Combine(Root, "Ærø 第二の夕日 target", "valheim_server_Data");
            Directory.CreateDirectory(target);
            var link = Path.Combine(Root, "link 第二");
            InstallIsolationService.CreateJunctionOrThrow(link, target);

            Assert.Equal(target, new DirectoryInfo(link).LinkTarget, ignoreCase: true);
            Assert.Equal(target, InstallIsolationService.JunctionTarget(link), ignoreCase: true);
            Assert.Null(InstallIsolationService.JunctionTarget(Path.GetDirectoryName(target)));

            Directory.Delete(target);
            Assert.Equal(target, InstallIsolationService.JunctionTarget(link), ignoreCase: true);
            Directory.Delete(link);
        }

        [Fact]
        public void A_copy_with_no_note_and_a_name_outside_ascii_follows_its_folders()
        {
            if (!JunctionsWork()) return;
            var install = Provision("Andre Solnedgang Ærø 第二の夕日");
            Assert.Contains("第二", install);
            File.Delete(Path.Combine(install, InstallIsolationService.InstanceMarkerName));

            SteamReplace("UnityPlayer.dll", "player 85, longer");
            SteamReplace("valheim_server.exe", "exe 85");

            var result = Service.RefreshFromBase(install);

            Assert.Contains("UnityPlayer.dll", result.Refreshed);
            Assert.Contains("valheim_server.exe", result.Refreshed);
            Assert.Empty(result.StillDifferent);
            AssertRootMatchesBase(install);
            Assert.Equal(Path.GetFullPath(BaseExe), InstallIsolationService.RecordedBaseExe(install), ignoreCase: true);
            Assert.False(Service.RefreshFromBase(install).Changed);
        }

        [Fact]
        public void A_base_missing_its_exe_is_never_followed()
        {
            if (!JunctionsWork()) return;
            var install = Provision("No Exe");
            SteamReplace("UnityPlayer.dll", "player 85");
            File.Delete(BaseExe);
            var before = Snapshot(install);

            var result = Service.RefreshFromBase(install);

            Assert.True(result.NothingToDo);
            Assert.Equal(before, Snapshot(install));
            Assert.Equal("player 6000.0.75f1", Read(install, "UnityPlayer.dll"));
        }

        [Fact]
        public void A_missing_folder_or_a_folder_that_is_not_a_copy_is_never_written()
        {
            var nowhere = Path.Combine(Root, "common", InstallIsolationService.InstancesRootName, "Never Made");
            Assert.True(Service.RefreshFromBase(nowhere).NothingToDo);
            Assert.True(Service.RefreshFromBase(null).NothingToDo);
            Assert.True(Service.RefreshFromBase("  ").NothingToDo);

            // The base install itself, even with a note in it pointing somewhere, is not a copy.
            File.WriteAllText(Path.Combine(BaseDir, InstallIsolationService.InstanceMarkerName),
                "{\"schema\":1,\"baseExe\":\"" + BaseExe.Replace("\\", "\\\\") + "\"}");
            var before = Snapshot(BaseDir);
            Assert.True(Service.RefreshFromBase(BaseDir).NothingToDo);
            Assert.Equal(before, Snapshot(BaseDir));
            Assert.False(Directory.Exists(nowhere));
        }

        // ---------------------------------------------------------------- 11. non ASCII

        [Fact]
        public void A_realm_name_outside_ascii_goes_through_the_whole_thing()
        {
            if (!JunctionsWork()) return;
            var install = Provision("Zweiter Sonnenuntergang Ærø 第二の夕日");
            Assert.Contains("第二", install);

            SteamReplace("UnityPlayer.dll", "player 85");
            SteamReplace("valheim_server.exe", "exe 85");

            var result = Service.RefreshFromBase(install);

            Assert.Contains("UnityPlayer.dll", result.Refreshed);
            Assert.Empty(result.StillDifferent);
            AssertRootMatchesBase(install);
            Assert.False(Service.RefreshFromBase(install).Changed);
        }

        // ---------------------------------------------------------------- 12. leftovers

        [Fact]
        public void A_leftover_from_an_earlier_run_is_cleaned()
        {
            if (!JunctionsWork()) return;
            var install = Provision("Leftovers");
            var aside = Path.Combine(install, "UnityPlayer.dll.bakaold-20260101T000000Z");
            var incoming = Path.Combine(install, "valheim_server.exe.bakanew-20260101T000000Z");
            File.WriteAllText(aside, "an old player a crash handler held");
            File.WriteAllText(incoming, "a new exe a pass that died never moved in");

            var result = Service.RefreshFromBase(install);

            Assert.False(File.Exists(aside));
            Assert.False(File.Exists(incoming));
            Assert.Empty(result.StillDifferent);
            AssertRootMatchesBase(install);
        }

        // ---------------------------------------------------------------- 13. half a swap

        [Fact]
        public void A_swap_that_fails_after_the_old_file_moved_aside_puts_it_back()
        {
            if (!JunctionsWork()) return;
            var install = Provision("Half Swap");
            SteamReplace("UnityPlayer.dll", "player 85");

            var asked = new List<string>();
            Service.BeforeSwapIn = name =>
            {
                asked.Add(name);
                // The old file really is aside at this moment.
                Assert.False(File.Exists(Path.Combine(install, name)));
                throw new IOException("injected: the move in failed");
            };

            var result = Service.RefreshFromBase(install);

            Assert.Equal(new[] { "UnityPlayer.dll" }, asked);
            Assert.Contains(result.NotRefreshed, f => f.Name == "UnityPlayer.dll" && f.Reason.Contains("injected"));
            Assert.Equal("player 6000.0.75f1", Read(install, "UnityPlayer.dll"));
            Assert.Equal(new[] { "UnityPlayer.dll" }, result.StillDifferent);
            Assert.DoesNotContain(Directory.EnumerateFiles(install), f => IsLeftover(f));
        }

        // ---------------------------------------------------------------- 15. stand ins

        [Fact]
        public void A_stand_in_written_before_the_refresh_existed_answers_nothing_to_do()
        {
            IInstallIsolationService stand = new OlderStandIn();
            var result = stand.RefreshFromBase(Path.Combine(Root, "anything"));

            Assert.True(result.NothingToDo);
            Assert.False(result.Changed);
            Assert.Empty(result.StillDifferent);
        }

        // ---------------------------------------------------------------- plumbing

        private string Provision(string name)
            => Service.ProvisionInstall(BaseExe, name, seedPluginsFromBase: false).InstallDirectory;

        /// <summary>Steam's way: write the new file beside the old, delete the old, rename the new in.</summary>
        private void SteamReplace(string name, string text)
        {
            var path = Path.Combine(BaseDir, name);
            File.WriteAllText(path + ".new", text);
            File.Delete(path);
            File.Move(path + ".new", path);
        }

        /// <summary>An editor's way of saving, which also breaks a hard link.</summary>
        private static void SaveReplace(string path, string text)
        {
            File.WriteAllText(path + ".tmp", text);
            File.Delete(path);
            File.Move(path + ".tmp", path);
        }

        private static string Read(string dir, string name)
            => Encoding.UTF8.GetString(File.ReadAllBytes(Path.Combine(dir, name)));

        /// <summary>Turns every junction in a copy into a real folder with the same files, the way a plain copy looks.</summary>
        private static void UnlinkFolders(string install)
        {
            foreach (var dir in Directory.GetDirectories(install))
            {
                var info = new DirectoryInfo(dir);
                if (!info.Attributes.HasFlag(FileAttributes.ReparsePoint)) continue;
                var files = Directory.GetFiles(dir).Select(f => (Path.GetFileName(f), File.ReadAllBytes(f))).ToList();
                Directory.Delete(dir);
                Directory.CreateDirectory(dir);
                foreach (var (name, bytes) in files) File.WriteAllBytes(Path.Combine(dir, name), bytes);
            }
        }

        /// <summary>Points one top level folder of a copy somewhere else, through a real junction.</summary>
        private static void Relink(string install, string name, string target)
        {
            var link = Path.Combine(install, name);
            if (Directory.Exists(link)) Directory.Delete(link);
            InstallIsolationService.CreateJunctionOrThrow(link, target);
        }

        /// <summary>Another base install with the same folders as the fixture's, and its own exe.</summary>
        private static string MakeBase(string dir, string exeText)
        {
            Directory.CreateDirectory(Path.Combine(dir, "valheim_server_Data"));
            File.WriteAllText(Path.Combine(dir, "valheim_server_Data", "globalgamemanagers"), "other data");
            Directory.CreateDirectory(Path.Combine(dir, "MonoBleedingEdge"));
            File.WriteAllText(Path.Combine(dir, "MonoBleedingEdge", "mono.dll"), "other mono");
            File.WriteAllText(Path.Combine(dir, "UnityPlayer.dll"), "player of another base");
            var exe = Path.Combine(dir, "valheim_server.exe");
            File.WriteAllText(exe, exeText);
            return exe;
        }

        private static bool IsLeftover(string path)
        {
            var name = Path.GetFileName(path);
            return name.Contains(InstallIsolationService.AsideMarker) || name.Contains(InstallIsolationService.IncomingMarker);
        }

        private void AssertRootMatchesBase(string install)
        {
            foreach (var name in BaseFiles)
            {
                var source = Path.Combine(BaseDir, name);
                if (!File.Exists(source)) continue;
                Assert.Equal(File.ReadAllBytes(source), File.ReadAllBytes(Path.Combine(install, name)));
            }
        }

        /// <summary>Every root entry of a folder with its last write time, in a fixed order.</summary>
        private static List<string> Snapshot(string dir)
            => Directory.EnumerateFileSystemEntries(dir)
                .Select(p => Path.GetFileName(p) + "|" + (File.Exists(p)
                    ? new FileInfo(p).LastWriteTimeUtc.Ticks + "|" + new FileInfo(p).Length
                    : "dir"))
                .OrderBy(s => s, StringComparer.Ordinal)
                .ToList();

        private bool JunctionsWork()
        {
            var target = Path.Combine(Root, "junction-probe-target");
            var link = Path.Combine(Root, "junction-probe-link");
            try
            {
                Directory.CreateDirectory(target);
                InstallIsolationService.CreateJunctionOrThrow(link, target);
                Directory.Delete(link);
                return true;
            }
            catch
            {
                return false;
            }
        }

        /// <summary>A delete that unlinks junctions and never follows one out of the temp folder.</summary>
        private static void DeleteTree(string dir)
        {
            var info = new DirectoryInfo(dir);
            if (!info.Exists) return;
            if (info.Attributes.HasFlag(FileAttributes.ReparsePoint)) { Directory.Delete(dir); return; }

            foreach (var sub in info.GetDirectories())
            {
                if (sub.Attributes.HasFlag(FileAttributes.ReparsePoint)) Directory.Delete(sub.FullName);
                else DeleteTree(sub.FullName);
            }

            foreach (var file in info.GetFiles())
            {
                file.Attributes = FileAttributes.Normal;
                file.Delete();
            }

            Directory.Delete(dir);
        }

        /// <summary>The isolation interface as a stand in written before the refresh existed implements it.</summary>
        private sealed class OlderStandIn : IInstallIsolationService
        {
            public IsolatedInstallResult ProvisionInstall(string baseExePath, string profileName, bool seedPluginsFromBase,
                string seedSourceBepInExDir = null) => throw new NotSupportedException();

            public bool IsManagedInstall(string installDir) => false;

            public void DeleteInstall(string installDir) => throw new NotSupportedException();

            public IReadOnlyList<string> ManagedInstallDirectories(string baseExePath) => Array.Empty<string>();

            public bool EnsureSharedBepInEx(string baseExePath, string installDir) => false;
        }

        /// <summary>The application logger without its file sink, keeping the level of each line.</summary>
        private sealed class Remembering : IApplicationLogger
        {
            private readonly object Gate = new();
            private readonly List<(LogEventLevel Level, string Text)> Kept = new();

            public List<(LogEventLevel Level, string Text)> Lines
            {
                get { lock (Gate) return Kept.ToList(); }
            }

            public event Action<string> LogReceived;

            public IEnumerable<string> LogBuffer => Lines.Select(l => l.Text);

            public void Write(LogEvent logEvent)
            {
                if (logEvent == null) return;
                var text = logEvent.RenderMessage();
                lock (Gate) Kept.Add((logEvent.Level, text));
                LogReceived?.Invoke(text);
            }

            public bool IsEnabled(LogEventLevel level) => true;

            public int Count(LogEventLevel level, string fragment)
                => Lines.Count(l => l.Level == level && l.Text.Contains(fragment, StringComparison.OrdinalIgnoreCase));
        }
    }
}
