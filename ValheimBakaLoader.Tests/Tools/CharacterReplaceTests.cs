using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using ValheimBakaLoader.Tools;
using Xunit;

namespace ValheimBakaLoader.Tests.Tools
{
    /// <summary>
    /// Replacing an earlier test character (1.3.4, issue 36-5). The owner's condition was a backup
    /// first, so every test here asks the same two things of a refusal or a failure: the old copy is
    /// byte for byte what it was, and no new file is left beside it. Only BakaLoader's own copy of
    /// the same character can be replaced, never the source, never a link, never while the game
    /// client runs, and never without a backup that read back the same.
    /// <para>
    /// Everything is a temp tree: no real save folder, no Steam folder, no BakaLoader data folder,
    /// and the game client check is always answered by the test, never by this PC's process list.
    /// </para>
    /// </summary>
    public class CharacterReplaceTests : IDisposable
    {
        private const string Account = "44957764";
        private static readonly DateTime Now = new DateTime(2026, 12, 1, 12, 34, 56, DateTimeKind.Utc);

        private readonly string Root;
        private readonly string SaveRoot;
        private readonly string SteamRoot;
        private readonly string BackupRoot;
        private readonly string Local;

        public CharacterReplaceTests()
        {
            Root = Path.Combine(Path.GetTempPath(), "vbl-charreplace-" + Guid.NewGuid().ToString("N"));
            SaveRoot = Path.Combine(Root, "LocalLow", "IronGate", "Valheim");
            SteamRoot = Path.Combine(Root, "Steam");
            BackupRoot = Path.Combine(Root, "BakaData", "backups", "characters");
            Local = Path.Combine(SaveRoot, "characters_local");
            Directory.CreateDirectory(Local);
        }

        public void Dispose()
        {
            try { DeleteTreeNoFollow(Root); } catch { /* temp folder, best effort */ }
        }

        // ------------------------------------------------------------------ helpers

        private static byte[] Write(string dir, string file, string name, int worlds = 2)
        {
            Directory.CreateDirectory(dir);
            var bytes = CharacterFileTests.GameLayout.Build(name, worlds: worlds).File;
            File.WriteAllBytes(Path.Combine(dir, file), bytes);
            return bytes;
        }

        private CharacterReplace Options(bool running = false, Func<string, byte[]> readBack = null, Action<string> beforeSwap = null,
            string backupRoot = "") => new CharacterReplace
        {
            BackupRoot = backupRoot == "" ? BackupRoot : backupRoot,
            GameClientRunning = () => running,
            UtcNow = () => Now,
            ReadBack = readBack,
            BeforeSwap = beforeSwap,
        };

        /// <summary>
        /// Ragnar, his real earlier copy made the way BakaLoader makes one, and then Ragnar played
        /// on (a third world), so a fresh copy is not the same bytes as the earlier one.
        /// </summary>
        private (byte[] Source, byte[] OldCopy) RagnarWithEarlierCopy()
        {
            Write(Local, "ragnar.fch", "Ragnar");
            CharacterCopy.Copy(SaveRoot, "characters_local", "ragnar.fch");
            var old = File.ReadAllBytes(Path.Combine(Local, "ragnar_bakat.fch"));
            var source = Write(Local, "ragnar.fch", "Ragnar", worlds: 3);
            return (source, old);
        }

        private string Target => Path.Combine(Local, "ragnar_bakat.fch");

        /// <summary>Every file under a folder with a hash of its bytes, links not followed.</summary>
        private static List<string> Tree(string dir)
        {
            if (!Directory.Exists(dir)) return new List<string>();
            using var sha = SHA256.Create();
            return Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories)
                .Select(f => f.Substring(dir.Length) + "|" + Convert.ToHexString(sha.ComputeHash(File.ReadAllBytes(f))))
                .OrderBy(f => f, StringComparer.Ordinal)
                .ToList();
        }

        private void NoNewFileLeft() =>
            Assert.Empty(Directory.EnumerateFiles(SaveRoot, "*" + CharacterCopy.NewFileSuffix, SearchOption.AllDirectories));

        private static string NameIn(string path)
        {
            Assert.True(CharacterFile.TryRead(File.ReadAllBytes(path), out var info, out var why), why);
            return info.Name;
        }

        // ------------------------------------------------------------------ the replace

        [Fact]
        public void The_old_copy_is_backed_up_and_read_back_then_a_fresh_copy_takes_its_place()
        {
            var (source, old) = RagnarWithEarlierCopy();

            var result = CharacterCopy.Copy(SaveRoot, null, "characters_local", "ragnar.fch", Options());

            Assert.True(result.Replaced);
            var backup = Path.Combine(BackupRoot, "20261201-123456", "characters_local", "ragnar_bakat.fch");
            Assert.Equal(backup, result.BackupPath);
            Assert.Equal(old, File.ReadAllBytes(backup));
            Assert.Equal(Target, result.Path);
            Assert.Equal("Ragnar_bakaT", NameIn(Target));
            Assert.True(CharacterFile.TryRead(source, out var info, out _));
            Assert.Equal(CharacterFile.Rename(info, "Ragnar_bakaT"), File.ReadAllBytes(Target));
            Assert.NotEqual(old, File.ReadAllBytes(Target));
            Assert.Equal(source, File.ReadAllBytes(Path.Combine(Local, "ragnar.fch")));
            NoNewFileLeft();
        }

        [Fact]
        public void A_replace_with_no_earlier_copy_is_a_plain_copy_and_backs_up_nothing()
        {
            Write(Local, "ragnar.fch", "Ragnar");

            var result = CharacterCopy.Copy(SaveRoot, null, "characters_local", "ragnar.fch", Options());

            Assert.False(result.Replaced);
            Assert.Null(result.BackupPath);
            Assert.Equal("Ragnar_bakaT", NameIn(Target));
            Assert.False(Directory.Exists(BackupRoot));
        }

        [Fact]
        public void Without_the_replace_flag_the_refusal_is_word_for_word_the_one_before_and_nothing_moves()
        {
            var (_, old) = RagnarWithEarlierCopy();
            var before = Tree(Root);

            foreach (var call in new Func<CharacterCopyResult>[]
            {
                () => CharacterCopy.Copy(SaveRoot, "characters_local", "ragnar.fch"),
                () => CharacterCopy.Copy(SaveRoot, null, "characters_local", "ragnar.fch"),
                () => CharacterCopy.Copy(SaveRoot, null, "characters_local", "ragnar.fch", null),
            })
            {
                var refusal = Assert.Throws<HostFacingException>(call);
                Assert.Equal("characters.copy.exists", refusal.MessageId);
                Assert.Equal("There is already a character file 'ragnar_bakat.fch', so 'Ragnar' was not copied. BakaLoader never writes over a character.",
                    refusal.Message);
                Assert.Equal(new[] { "file", "name" }, refusal.Params.Keys.OrderBy(k => k, StringComparer.Ordinal).ToArray());
                Assert.Equal("ragnar_bakat.fch", refusal.Params["file"]);
                Assert.Equal("Ragnar", refusal.Params["name"]);
            }

            Assert.Equal(old, File.ReadAllBytes(Target));
            Assert.Equal(before, Tree(Root));
        }

        [Fact]
        public void Two_replaces_in_one_second_keep_two_backups()
        {
            var (_, old) = RagnarWithEarlierCopy();
            var first = CharacterCopy.Copy(SaveRoot, null, "characters_local", "ragnar.fch", Options());
            var middle = File.ReadAllBytes(Target);
            Write(Local, "ragnar.fch", "Ragnar", worlds: 4);

            var second = CharacterCopy.Copy(SaveRoot, null, "characters_local", "ragnar.fch", Options());

            Assert.Equal(Path.Combine(BackupRoot, "20261201-123456-2", "characters_local", "ragnar_bakat.fch"), second.BackupPath);
            Assert.Equal(old, File.ReadAllBytes(first.BackupPath));
            Assert.Equal(middle, File.ReadAllBytes(second.BackupPath));
        }

        // ------------------------------------------------------------------ refusals: not ours

        /// <summary>
        /// A file under the copy's name that does not read as exactly name_bakaT: a character the
        /// host renamed by hand, the suffix in another case, another character's copy, or a file
        /// that is not a character at all. None of them is BakaLoader's copy of Ragnar.
        /// </summary>
        [Theory]
        [InlineData("Ragnar")]
        [InlineData("Ragnar_bakat")]
        [InlineData("ragnar_bakaT")]
        [InlineData("Bjorn_bakaT")]
        [InlineData(null)]
        public void A_file_under_the_copy_name_that_is_not_our_copy_of_this_character_is_refused(string inside)
        {
            var source = Write(Local, "ragnar.fch", "Ragnar");
            if (inside != null) Write(Local, "ragnar_bakat.fch", inside);
            else File.WriteAllBytes(Target, new byte[] { 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12 });
            var before = Tree(Root);

            var refusal = Assert.Throws<HostFacingException>(() =>
                CharacterCopy.Copy(SaveRoot, null, "characters_local", "ragnar.fch", Options()));

            Assert.Equal("characters.copy.notOurs", refusal.MessageId);
            Assert.Equal(before, Tree(Root));
            Assert.Equal(source, File.ReadAllBytes(Path.Combine(Local, "ragnar.fch")));
            Assert.False(Directory.Exists(BackupRoot));
            Assert.False(Assert.Single(CharacterCopy.List(SaveRoot), c => c.File == "ragnar.fch").CopyOurs);
        }

        /// <summary>
        /// A character whose file already carries the copy's name, ragnar_bakat.fch with Ragnar
        /// inside: its copy would be written over the source itself. That is refused before
        /// anything is read for a backup.
        /// </summary>
        [Fact]
        public void A_target_that_is_the_source_itself_is_refused()
        {
            var source = Write(Local, "Ragnar_bakaT.fch", "Ragnar");
            var before = Tree(Root);

            var refusal = Assert.Throws<HostFacingException>(() =>
                CharacterCopy.Copy(SaveRoot, null, "characters_local", "Ragnar_bakaT.fch", Options()));

            Assert.Equal("characters.copy.notOurs", refusal.MessageId);
            Assert.Equal(source, File.ReadAllBytes(Path.Combine(Local, "Ragnar_bakaT.fch")));
            Assert.Equal(before, Tree(Root));
            Assert.False(Directory.Exists(BackupRoot));
        }

        /// <summary>
        /// A nested test copy (D6): Ragnar_bakaT's own copy is ragnar_bakat_bakat.fch, and only that
        /// file is replaced. ragnar_bakat.fch is the source here and is never touched.
        /// </summary>
        [Fact]
        public void A_nested_source_replaces_its_own_copy_only_never_the_copy_it_came_from()
        {
            Write(Local, "ragnar.fch", "Ragnar");
            CharacterCopy.Copy(SaveRoot, "characters_local", "ragnar.fch");
            var nestedSource = File.ReadAllBytes(Target);
            CharacterCopy.Copy(SaveRoot, "characters_local", "ragnar_bakat.fch");
            var nested = Path.Combine(Local, "ragnar_bakat_bakat.fch");
            var old = File.ReadAllBytes(nested);
            var listed = Assert.Single(CharacterCopy.List(SaveRoot), c => c.File == "ragnar_bakat.fch");
            Assert.True(listed.CopyExists);
            Assert.True(listed.CopyOurs);

            var result = CharacterCopy.Copy(SaveRoot, null, "characters_local", "ragnar_bakat.fch", Options());

            Assert.Equal(nested, result.Path);
            Assert.Equal(old, File.ReadAllBytes(result.BackupPath));
            Assert.Equal("Ragnar_bakaT_bakaT", NameIn(nested));
            Assert.Equal(nestedSource, File.ReadAllBytes(Target));
        }

        [Fact]
        public void A_copy_folder_that_is_a_junction_is_refused_and_nothing_behind_it_changes()
        {
            // A Steam Cloud character's copy goes to characters_local, so that folder can be a
            // junction while the source is read where Steam keeps it.
            Directory.Delete(Local);
            var outside = Path.Combine(Root, "elsewhere");
            Directory.CreateDirectory(outside);
            var cloud = Path.Combine(SteamRoot, "userdata", Account, "892970", "remote", "characters");
            Write(cloud, "astrid.fch", "Astrid");
            Assert.True(CharacterFile.TryRead(File.ReadAllBytes(Path.Combine(cloud, "astrid.fch")), out var info, out _));
            File.WriteAllBytes(Path.Combine(outside, "astrid_bakat.fch"), CharacterFile.Rename(info, "Astrid_bakaT"));
            Assert.True(MakeJunction(Local, outside), "a directory junction could not be made in the temp folder");
            var behind = Tree(outside);

            var refusal = Assert.Throws<HostFacingException>(() =>
                CharacterCopy.Copy(SaveRoot, SteamRoot, "cloud:" + Account, "astrid.fch", Options()));

            Assert.Equal("characters.copy.notOurs", refusal.MessageId);
            Assert.Equal(behind, Tree(outside));
            Assert.False(Directory.Exists(BackupRoot));
            Assert.False(Assert.Single(CharacterCopy.List(SaveRoot, SteamRoot)).CopyOurs);
        }

        [Fact]
        public void A_target_that_is_a_symbolic_link_is_refused_and_the_file_it_points_at_is_untouched()
        {
            Write(Local, "ragnar.fch", "Ragnar");
            var outside = Path.Combine(Root, "elsewhere");
            Directory.CreateDirectory(outside);
            CharacterCopy.Copy(SaveRoot, "characters_local", "ragnar.fch");
            File.Move(Target, Path.Combine(outside, "real.fch"));
            try { File.CreateSymbolicLink(Target, Path.Combine(outside, "real.fch")); }
            catch (Exception e) when (e is UnauthorizedAccessException || e is IOException)
            {
                // Windows without developer mode or the right to make one: the junction test above
                // covers the link refusal, and this box says so rather than passing quietly.
                Console.WriteLine("A file symbolic link could not be made here, so the file link case was not run: " + e.Message);
                return;
            }
            var behind = Tree(outside);

            var refusal = Assert.Throws<HostFacingException>(() =>
                CharacterCopy.Copy(SaveRoot, null, "characters_local", "ragnar.fch", Options()));

            Assert.Equal("characters.copy.notOurs", refusal.MessageId);
            Assert.Equal(behind, Tree(outside));
            Assert.True(new FileInfo(Target).Attributes.HasFlag(FileAttributes.ReparsePoint));
            Assert.False(Directory.Exists(BackupRoot));
            NoNewFileLeft();
        }

        // ------------------------------------------------------------------ refusals: the game, the backup

        [Fact]
        public void A_running_game_client_refuses_the_replace_before_any_backup()
        {
            var (_, old) = RagnarWithEarlierCopy();
            var before = Tree(Root);

            var refusal = Assert.Throws<HostFacingException>(() =>
                CharacterCopy.Copy(SaveRoot, null, "characters_local", "ragnar.fch", Options(running: true)));

            Assert.Equal("characters.copy.gameRunning", refusal.MessageId);
            Assert.Equal(old, File.ReadAllBytes(Target));
            Assert.Equal(before, Tree(Root));
            Assert.False(Directory.Exists(BackupRoot));
        }

        [Fact]
        public void No_backups_folder_refuses_the_replace()
        {
            var (_, old) = RagnarWithEarlierCopy();

            foreach (var root in new[] { null, "  ", "relative\\backups" })
            {
                var refusal = Assert.Throws<HostFacingException>(() =>
                    CharacterCopy.Copy(SaveRoot, null, "characters_local", "ragnar.fch", Options(backupRoot: root)));
                Assert.Equal("characters.copy.backupFailed", refusal.MessageId);
                Assert.Equal(old, File.ReadAllBytes(Target));
            }
            NoNewFileLeft();
        }

        [Fact]
        public void A_backup_that_cannot_be_written_refuses_the_replace_and_the_old_copy_stays()
        {
            var (_, old) = RagnarWithEarlierCopy();
            // A file where the backups folder would be: the folder cannot be made.
            Directory.CreateDirectory(Path.GetDirectoryName(BackupRoot)!);
            File.WriteAllText(BackupRoot, "in the way");

            var refusal = Assert.Throws<HostFacingException>(() =>
                CharacterCopy.Copy(SaveRoot, null, "characters_local", "ragnar.fch", Options()));

            Assert.Equal("characters.copy.backupFailed", refusal.MessageId);
            Assert.Equal(old, File.ReadAllBytes(Target));
            Assert.Equal("in the way", File.ReadAllText(BackupRoot));
            NoNewFileLeft();
        }

        [Fact]
        public void A_backup_that_reads_back_different_refuses_the_replace_and_is_not_kept()
        {
            var (_, old) = RagnarWithEarlierCopy();
            byte[] Lying(string path)
            {
                var bytes = File.ReadAllBytes(path);
                if (path.StartsWith(BackupRoot, StringComparison.OrdinalIgnoreCase)) bytes[bytes.Length / 2] ^= 0x5A;
                return bytes;
            }

            var refusal = Assert.Throws<HostFacingException>(() =>
                CharacterCopy.Copy(SaveRoot, null, "characters_local", "ragnar.fch", Options(readBack: Lying)));

            Assert.Equal("characters.copy.backupFailed", refusal.MessageId);
            Assert.Equal(old, File.ReadAllBytes(Target));
            Assert.Empty(Directory.EnumerateFiles(BackupRoot, "*", SearchOption.AllDirectories));
            NoNewFileLeft();
        }

        // ------------------------------------------------------------------ failures after the backup

        [Fact]
        public void A_new_file_that_does_not_read_back_leaves_the_old_copy_and_no_new_file()
        {
            var (_, old) = RagnarWithEarlierCopy();
            byte[] Lying(string path) => path.EndsWith(CharacterCopy.NewFileSuffix, StringComparison.Ordinal)
                ? new byte[] { 9, 9, 9 }
                : File.ReadAllBytes(path);

            var refusal = Assert.Throws<HostFacingException>(() =>
                CharacterCopy.Copy(SaveRoot, null, "characters_local", "ragnar.fch", Options(readBack: Lying)));

            Assert.Equal("characters.copy.failed", refusal.MessageId);
            Assert.Equal(old, File.ReadAllBytes(Target));
            NoNewFileLeft();
            // The backup was made and read back before the failure, and it is still the old copy.
            Assert.Equal(old, File.ReadAllBytes(Assert.Single(Directory.EnumerateFiles(BackupRoot, "*", SearchOption.AllDirectories))));
        }

        [Fact]
        public void A_failure_between_the_backup_and_the_swap_leaves_the_old_copy_and_no_new_file()
        {
            var (_, old) = RagnarWithEarlierCopy();
            string seen = null;

            var refusal = Assert.Throws<HostFacingException>(() =>
                CharacterCopy.Copy(SaveRoot, null, "characters_local", "ragnar.fch", Options(beforeSwap: temp =>
                {
                    seen = temp;
                    Assert.True(File.Exists(temp));
                    throw new IOException("the disk went away");
                })));

            Assert.Equal("characters.copy.failed", refusal.MessageId);
            Assert.Equal(Target + CharacterCopy.NewFileSuffix, seen);
            Assert.Equal(old, File.ReadAllBytes(Target));
            NoNewFileLeft();
        }

        [Fact]
        public void An_old_copy_that_changes_after_its_backup_is_not_thrown_away()
        {
            var (_, old) = RagnarWithEarlierCopy();
            var changed = (byte[])old.Clone();
            changed[changed.Length - 1] ^= 0x01;

            var refusal = Assert.Throws<HostFacingException>(() =>
                CharacterCopy.Copy(SaveRoot, null, "characters_local", "ragnar.fch", Options(beforeSwap: _ =>
                    File.WriteAllBytes(Target, changed))));

            Assert.Equal("characters.copy.failed", refusal.MessageId);
            Assert.Equal(changed, File.ReadAllBytes(Target));
            NoNewFileLeft();
        }

        [Fact]
        public void A_file_already_at_the_new_files_name_is_refused_and_left_where_it_is()
        {
            var (_, old) = RagnarWithEarlierCopy();
            var inTheWay = Target + CharacterCopy.NewFileSuffix;
            File.WriteAllText(inTheWay, "not ours");

            var refusal = Assert.Throws<HostFacingException>(() =>
                CharacterCopy.Copy(SaveRoot, null, "characters_local", "ragnar.fch", Options()));

            Assert.Equal("characters.copy.failed", refusal.MessageId);
            Assert.Equal(old, File.ReadAllBytes(Target));
            Assert.Equal("not ours", File.ReadAllText(inTheWay));
        }

        // ------------------------------------------------------------------ names and places

        [Theory]
        [InlineData("Åsa", "åsa.fch", "åsa_bakat.fch")]
        [InlineData("雪風", "雪風.fch", "雪風_bakat.fch")]
        public void A_name_outside_ASCII_goes_through_the_backup_and_the_replace(string name, string file, string copyFile)
        {
            Write(Local, file, name);
            CharacterCopy.Copy(SaveRoot, "characters_local", file);
            var target = Path.Combine(Local, copyFile);
            var old = File.ReadAllBytes(target);
            Write(Local, file, name, worlds: 3);
            Assert.True(Assert.Single(CharacterCopy.List(SaveRoot), c => c.File == file).CopyOurs);

            var result = CharacterCopy.Copy(SaveRoot, null, "characters_local", file, Options());

            Assert.Equal(copyFile, result.File);
            Assert.Equal(name + CharacterCopy.Suffix, result.Name);
            Assert.Equal(Path.Combine(BackupRoot, "20261201-123456", "characters_local", copyFile), result.BackupPath);
            Assert.Equal(old, File.ReadAllBytes(result.BackupPath));
            Assert.Equal(name + CharacterCopy.Suffix, NameIn(target));
            NoNewFileLeft();
        }

        [Fact]
        public void A_Steam_Cloud_source_is_replaced_in_characters_local_and_Steams_folder_is_never_written()
        {
            var cloud = Path.Combine(SteamRoot, "userdata", Account, "892970", "remote", "characters");
            Write(cloud, "astrid.fch", "Astrid");
            CharacterCopy.Copy(SaveRoot, SteamRoot, "cloud:" + Account, "astrid.fch");
            var target = Path.Combine(Local, "astrid_bakat.fch");
            var old = File.ReadAllBytes(target);
            Write(cloud, "astrid.fch", "Astrid", worlds: 3);
            var steamBefore = Tree(SteamRoot);
            var listed = Assert.Single(CharacterCopy.List(SaveRoot, SteamRoot), c => c.Source == CharacterCopy.CloudSource);
            Assert.True(listed.CopyExists);
            Assert.True(listed.CopyOurs);

            var result = CharacterCopy.Copy(SaveRoot, SteamRoot, "cloud:" + Account, "astrid.fch", Options());

            Assert.Equal(target, result.Path);
            Assert.Equal("characters_local", result.Folder);
            Assert.Equal(Path.Combine(BackupRoot, "20261201-123456", "characters_local", "astrid_bakat.fch"), result.BackupPath);
            Assert.Equal(old, File.ReadAllBytes(result.BackupPath));
            Assert.Equal("Astrid_bakaT", NameIn(target));
            Assert.Equal(steamBefore, Tree(SteamRoot));
            Assert.Empty(Directory.EnumerateFiles(SteamRoot, "*" + CharacterCopy.NewFileSuffix, SearchOption.AllDirectories));
            Assert.Empty(Directory.EnumerateFiles(SteamRoot, "*_bakat*", SearchOption.AllDirectories));
        }

        [Fact]
        public void The_list_marks_only_our_own_earlier_copy_as_ours()
        {
            Write(Local, "ragnar.fch", "Ragnar");
            Write(Local, "bjorn.fch", "Bjorn");
            Write(Local, "astrid.fch", "Astrid");
            CharacterCopy.Copy(SaveRoot, "characters_local", "ragnar.fch");
            Write(Local, "bjorn_bakat.fch", "Bjorn");

            var list = CharacterCopy.List(SaveRoot);

            var ragnar = Assert.Single(list, c => c.File == "ragnar.fch");
            Assert.True(ragnar.CopyExists);
            Assert.True(ragnar.CopyOurs);
            var bjorn = Assert.Single(list, c => c.File == "bjorn.fch");
            Assert.True(bjorn.CopyExists);
            Assert.False(bjorn.CopyOurs);
            var astrid = Assert.Single(list, c => c.File == "astrid.fch");
            Assert.False(astrid.CopyExists);
            Assert.False(astrid.CopyOurs);
        }

        [Fact]
        public void The_backups_folder_sits_under_BakaLoaders_own_data_folder()
        {
            var data = Path.Combine(Root, "data");
            Assert.Equal(Path.Combine(data, "backups", "characters"), CharacterCopy.BackupRootUnder(data));
            Assert.Null(CharacterCopy.BackupRootUnder(null));
            Assert.Equal("valheim", CharacterCopy.GameClientProcessName);
        }

        // ------------------------------------------------------------------ links

        /// <summary>A directory junction made through cmd with no window, as ConfigFilesTests makes one.</summary>
        private static bool MakeJunction(string link, string target)
        {
            try
            {
                var start = new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{link}\" \"{target}\"")
                {
                    CreateNoWindow = true,
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    WindowStyle = ProcessWindowStyle.Hidden,
                };
                using var p = Process.Start(start)!;
                p.StandardOutput.ReadToEnd();
                p.StandardError.ReadToEnd();
                p.WaitForExit(10000);
                return Directory.Exists(link) && new DirectoryInfo(link).Attributes.HasFlag(FileAttributes.ReparsePoint);
            }
            catch
            {
                return false;
            }
        }

        /// <summary>Removes the temp tree without ever following a link out of it.</summary>
        private static void DeleteTreeNoFollow(string dir)
        {
            if (!Directory.Exists(dir)) return;
            foreach (var entry in Directory.EnumerateFileSystemEntries(dir))
            {
                var attributes = File.GetAttributes(entry);
                if (attributes.HasFlag(FileAttributes.ReparsePoint))
                {
                    if (attributes.HasFlag(FileAttributes.Directory)) Directory.Delete(entry);
                    else File.Delete(entry);
                }
                else if (attributes.HasFlag(FileAttributes.Directory)) DeleteTreeNoFollow(entry);
                else File.Delete(entry);
            }
            Directory.Delete(dir);
        }
    }
}
