using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Moq;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using ValheimBakaLoader.Game;
using ValheimBakaLoader.Tests.Tools;
using ValheimBakaLoader.Tools;
using ValheimBakaLoader.Tools.Data;
using ValheimBakaLoader.Tools.Http;
using ValheimBakaLoader.Tools.Logging;
using ValheimBakaLoader.Tools.Processes;
using Xunit;

namespace ValheimBakaLoader.Tests.Game
{
    /// <summary>
    /// The start path brings a server's own copy of the install in line with its base before
    /// the process starts, for a copy and only for a copy, and leaves the server down with the
    /// file named when an exe or dll in it still differs. Every start comes through the two
    /// branches these drive: the Start button, the auto start, the crash relaunch, the scheduled
    /// and empty restarts and the held launch retry all go through BeginLaunch. Nothing here
    /// starts a real process; the process provider only writes down what it was asked.
    /// </summary>
    [Collection(WallClockCollection.Name)]
    public class ValheimServerInstallCopyTests : IDisposable
    {
        private readonly string Root = Path.Combine(Path.GetTempPath(), "vbl-copystart-" + Guid.NewGuid().ToString("N"));
        private readonly List<string> Order = new();
        private readonly OrderedProcesses Processes;
        private readonly IDisposable OwnRecords;
        private readonly List<ServiceProvider> Providers = new();
        private readonly List<ValheimServer> Servers = new();

        public ValheimServerInstallCopyTests()
        {
            // A record book of its own: a start clears the realm's companion plugin records.
            OwnRecords = CompanionPluginStatus.BeginOwnRecords();
            Processes = new OrderedProcesses(Order);
            Directory.CreateDirectory(Root);
        }

        public void Dispose()
        {
            foreach (var server in Servers) { try { server.Dispose(); } catch { /* best effort */ } }
            foreach (var provider in Providers) { try { provider.Dispose(); } catch { /* best effort */ } }
            try { DeleteTree(Root); } catch { /* best effort */ }
            OwnRecords.Dispose();
            GC.SuppressFinalize(this);
        }

        // ---------------------------------------------------------------- 14. called, and in order

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public async Task A_copy_is_refreshed_before_the_process_starts(bool guarded)
        {
            var isolation = new RecordingIsolation(Order);
            var server = Build(isolation);
            if (guarded) server.ConfirmLaunchAsync = _ => Task.FromResult(LaunchDecision.Go());

            var exe = MakeExe(Path.Combine(Root, "common", InstallIsolationService.InstancesRootName, "Second Sunset"));
            server.Start(Options(exe));

            await WaitUntil(() => server.Status == ServerStatus.Starting);

            Assert.Equal(new[] { "refresh:" + Path.GetDirectoryName(exe), "process" }, Snapshot());
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public async Task A_server_run_straight_from_its_base_install_is_never_refreshed(bool guarded)
        {
            var isolation = new RecordingIsolation(Order);
            var server = Build(isolation);
            if (guarded) server.ConfirmLaunchAsync = _ => Task.FromResult(LaunchDecision.Go());

            var exe = MakeExe(Path.Combine(Root, "common", "Valheim dedicated server"));
            server.Start(Options(exe));

            await WaitUntil(() => server.Status == ServerStatus.Starting);

            Assert.Equal(new[] { "process" }, Snapshot());
        }

        [Fact]
        public async Task An_automatic_start_of_a_copy_is_refreshed_too()
        {
            var isolation = new RecordingIsolation(Order);
            var server = Build(isolation);
            server.ConfirmLaunchAsync = _ => Task.FromResult(LaunchDecision.Go());

            var exe = MakeExe(Path.Combine(Root, "common", InstallIsolationService.InstancesRootName, "Auto"));
            server.StartAutomatically(Options(exe));

            await WaitUntil(() => server.Status == ServerStatus.Starting);
            Assert.Equal(new[] { "refresh:" + Path.GetDirectoryName(exe), "process" }, Snapshot());
        }

        // ---------------------------------------------------------------- E9. the refusal

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public async Task A_copy_still_holding_an_old_player_is_not_started_and_the_file_is_named(bool guarded)
        {
            var isolation = new RecordingIsolation(Order)
            {
                Answer = new InstallRefreshResult
                {
                    BaseExe = "x",
                    NotRefreshed = new[] { new InstallRefreshFailure("UnityPlayer.dll", "in use") },
                    StillDifferent = new[] { "UnityPlayer.dll" },
                },
            };
            var server = Build(isolation);
            if (guarded) server.ConfirmLaunchAsync = _ => Task.FromResult(LaunchDecision.Go());

            LaunchSettledEventArgs settled = null;
            server.LaunchSettled += (_, e) => settled = e;

            var exe = MakeExe(Path.Combine(Root, "common", InstallIsolationService.InstancesRootName, "Stale"));
            server.Start(Options(exe));

            await WaitUntil(() => settled != null);

            Assert.Equal(ServerStatus.Stopped, server.Status);
            Assert.DoesNotContain("process", Snapshot());
            Assert.Contains("UnityPlayer.dll", settled.Error);
            Assert.Equal(HostCatalog.T(ValheimServer.StaleInstallCopyMessageId, ("file", "UnityPlayer.dll")), settled.Error);
            Assert.Contains("crash box", settled.Error);
            Assert.False(settled.Held);

            // The claim was given back, so the next start is live; a manual start schedules nothing.
            Assert.True(server.CanStart);
            Assert.False(server.LaunchRetryArmed);
        }

        [Fact]
        public async Task An_automatic_start_refused_over_a_stale_copy_asks_again_later()
        {
            var isolation = new RecordingIsolation(Order)
            {
                Answer = new InstallRefreshResult { BaseExe = "x", StillDifferent = new[] { "valheim_server.exe" } },
            };
            var server = Build(isolation);
            server.ConfirmLaunchAsync = _ => Task.FromResult(LaunchDecision.Go());

            LaunchSettledEventArgs settled = null;
            server.LaunchSettled += (_, e) => settled = e;

            var exe = MakeExe(Path.Combine(Root, "common", InstallIsolationService.InstancesRootName, "Crash Relaunch"));
            server.StartAutomatically(Options(exe));
            await WaitUntil(() => settled != null);

            Assert.Contains("valheim_server.exe", settled.Error);
            Assert.True(server.LaunchRetryArmed);
        }

        /// <summary>
        /// Item 3 end to end with the real service: the copy's UnityPlayer.dll is held with no
        /// sharing at all, so not even a rename gets through. The start is refused with that
        /// file named, and no process is asked for. Without the note (B5b, a copy made before
        /// the note existed, as both of the owner's were) the refresh still runs, from the base
        /// the copy's junctions point at, and the held file still refuses the start.
        /// </summary>
        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public async Task A_real_copy_whose_old_player_cannot_be_moved_is_refused_by_name(bool withNote)
        {
            var isolation = new InstallIsolationService(Mock.Of<IApplicationLogger>());
            var baseDir = Path.Combine(Root, "common", "Valheim dedicated server");
            Directory.CreateDirectory(Path.Combine(baseDir, "valheim_server_Data"));
            var baseExe = MakeExe(baseDir);
            File.WriteAllText(Path.Combine(baseDir, "UnityPlayer.dll"), "player 75");

            IsolatedInstallResult made;
            try { made = isolation.ProvisionInstall(baseExe, "Held", seedPluginsFromBase: false); }
            catch (IOException) { return; }   // this machine or policy will not make junctions

            var note = Path.Combine(made.InstallDirectory, InstallIsolationService.InstanceMarkerName);
            if (!withNote) File.Delete(note);

            File.WriteAllText(Path.Combine(baseDir, "UnityPlayer.dll.new"), "player 85, longer than before");
            File.Delete(Path.Combine(baseDir, "UnityPlayer.dll"));
            File.Move(Path.Combine(baseDir, "UnityPlayer.dll.new"), Path.Combine(baseDir, "UnityPlayer.dll"));

            var server = Build(isolation);
            server.ConfirmLaunchAsync = _ => Task.FromResult(LaunchDecision.Go());
            LaunchSettledEventArgs settled = null;
            server.LaunchSettled += (_, e) => settled = e;

            using (new FileStream(Path.Combine(made.InstallDirectory, "UnityPlayer.dll"), FileMode.Open, FileAccess.Read, FileShare.None))
            {
                server.Start(Options(made.ServerExePath));
                await WaitUntil(() => settled != null);
            }

            Assert.Equal(ServerStatus.Stopped, server.Status);
            Assert.DoesNotContain("process", Snapshot());
            Assert.Contains("UnityPlayer.dll", settled.Error);
            Assert.Equal("player 75", File.ReadAllText(Path.Combine(made.InstallDirectory, "UnityPlayer.dll")));

            // Let go of the file and the same start goes ahead, on the new player.
            settled = null;
            server.Start(Options(made.ServerExePath));
            await WaitUntil(() => server.Status == ServerStatus.Starting);
            Assert.Equal("player 85, longer than before", File.ReadAllText(Path.Combine(made.InstallDirectory, "UnityPlayer.dll")));
            Assert.Equal(Path.GetFullPath(baseExe), InstallIsolationService.RecordedBaseExe(made.InstallDirectory), ignoreCase: true);
        }

        // ---------------------------------------------------------------- the recorded build

        [Fact]
        public async Task When_the_refresh_changed_the_exe_the_build_recorded_as_launched_is_the_new_one()
        {
            // A copy has no Steam manifest of its own, so its build is a hash of its exe and the
            // game assembly. The guard reads it before the refresh; what is recorded as launched
            // has to be read after it, or the next start asks about a build change that is not one.
            var exe = MakeExe(Path.Combine(Root, "common", InstallIsolationService.InstancesRootName, "Rehash"));
            var isolation = new RecordingIsolation(Order)
            {
                OnRefresh = dir => File.WriteAllText(Path.Combine(dir, "valheim_server.exe"), "the new exe from the base"),
                Answer = new InstallRefreshResult { BaseExe = "x", Refreshed = new[] { "valheim_server.exe" } },
            };
            var server = Build(isolation);

            string guarded = null;
            server.ConfirmLaunchAsync = context =>
            {
                guarded = context.Current?.Identity;
                return Task.FromResult(LaunchDecision.Go());
            };

            server.Start(Options(exe));
            await WaitUntil(() => server.Status == ServerStatus.Starting);

            var launched = (string)typeof(ValheimServer)
                .GetField("LaunchedBuildIdentity", BindingFlags.Instance | BindingFlags.NonPublic)!
                .GetValue(server);

            Assert.NotNull(guarded);
            Assert.Equal(ServerBuildTracker.Probe(exe).Identity, launched);
            Assert.NotEqual(guarded, launched);
        }

        // ---------------------------------------------------------------- 15. stand ins

        [Fact]
        public async Task A_stand_in_that_answers_nothing_or_null_lets_the_start_go()
        {
            var exe = MakeExe(Path.Combine(Root, "common", InstallIsolationService.InstancesRootName, "Loose Mock"));

            // A loose mock answers null for a class it cannot make.
            var loose = Build(new Mock<IInstallIsolationService>().Object);
            loose.Start(Options(exe));
            Assert.Equal(ServerStatus.Starting, loose.Status);

            var nothing = Build(new RecordingIsolation(Order) { Answer = InstallRefreshResult.Nothing });
            nothing.ConfirmLaunchAsync = _ => Task.FromResult(LaunchDecision.Go());
            nothing.Start(Options(exe));
            await WaitUntil(() => nothing.Status == ServerStatus.Starting);
        }

        [Fact]
        public void A_refresh_that_throws_is_logged_and_never_blocks_a_start()
        {
            var exe = MakeExe(Path.Combine(Root, "common", InstallIsolationService.InstancesRootName, "Throws"));
            var server = Build(new RecordingIsolation(Order) { OnRefresh = _ => throw new IOException("disk gone") });

            server.Start(Options(exe));

            Assert.Equal(ServerStatus.Starting, server.Status);
        }

        // ---------------------------------------------------------------- plumbing

        private ValheimServer Build(IInstallIsolationService isolation)
        {
            var collection = new ServiceCollection();
            Program.ConfigureServices(collection, Array.Empty<string>());
            collection.Replace(ServiceDescriptor.Singleton<IFileProvider>(new MockDataFileProvider()));
            collection.Replace(ServiceDescriptor.Singleton<IProcessProvider>(Processes));
            collection.Replace(ServiceDescriptor.Singleton<IHttpClientProvider>(new MockHttpClientProvider()));
            collection.Replace(ServiceDescriptor.Singleton<IUserPreferencesProvider>(new MockUserPreferencesProvider()));
            collection.Replace(ServiceDescriptor.Singleton(isolation));

            var provider = collection.BuildServiceProvider();
            Providers.Add(provider);
            var server = provider.GetRequiredService<ValheimServer>();
            Servers.Add(server);
            return server;
        }

        private string MakeExe(string dir)
        {
            Directory.CreateDirectory(dir);
            var exe = Path.Combine(dir, "valheim_server.exe");
            File.WriteAllText(exe, "the old exe");
            return exe;
        }

        private ValheimServerOptions Options(string exe)
        {
            var saves = Path.Combine(Root, "saves");
            Directory.CreateDirectory(saves);
            return new ValheimServerOptions
            {
                Name = "Copy Test Server",
                WorldName = "Copy Test World",
                Password = "hunter2",
                Port = 2456,
                SaveInterval = 30,
                Backups = 1,
                BackupShort = 60,
                BackupLong = 120,
                LogToFile = false,
                ServerExePath = exe,
                SaveDataFolderPath = saves,
            };
        }

        private string[] Snapshot()
        {
            lock (Order) return Order.ToArray();
        }

        private static async Task WaitUntil(Func<bool> condition, int timeoutMs = 30000)
        {
            var deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
            while (!condition() && DateTime.UtcNow < deadline) await Task.Delay(10);
            Assert.True(condition(), "The condition never came true.");
        }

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

        /// <summary>The isolation service as the start path sees it, writing down each refresh.</summary>
        private sealed class RecordingIsolation : IInstallIsolationService
        {
            private readonly List<string> Order;

            public RecordingIsolation(List<string> order) => Order = order;

            public InstallRefreshResult Answer { get; init; } = new() { BaseExe = "x" };

            public Action<string> OnRefresh { get; init; }

            public InstallRefreshResult RefreshFromBase(string installDir)
            {
                lock (Order) Order.Add("refresh:" + installDir);
                OnRefresh?.Invoke(installDir);
                return Answer;
            }

            public IsolatedInstallResult ProvisionInstall(string baseExePath, string profileName, bool seedPluginsFromBase,
                string seedSourceBepInExDir = null) => throw new NotSupportedException();

            public bool IsManagedInstall(string installDir) => InstallIsolationService.IsManagedInstallDirectory(installDir);

            public void DeleteInstall(string installDir) => throw new NotSupportedException();

            public IReadOnlyList<string> ManagedInstallDirectories(string baseExePath) => Array.Empty<string>();

            public bool EnsureSharedBepInEx(string baseExePath, string installDir) => false;
        }

        /// <summary>The test process provider, writing down the moment a process is asked for.</summary>
        private sealed class OrderedProcesses : IProcessProvider
        {
            private readonly MockProcessProvider Inner = new();
            private readonly List<string> Order;

            public OrderedProcesses(List<string> order) => Order = order;

            public void AddProcess(string key, Process process) => Inner.AddProcess(key, process);

            public Process GetProcess(string key) => Inner.GetProcess(key);

            public Process AddBackgroundProcess(string key, string command, string args)
            {
                lock (Order) Order.Add("process");
                return Inner.AddBackgroundProcess(key, command, args);
            }

            public void StartIO(Process process) => Inner.StartIO(process);

            public void SafelyKillProcess(string key) => Inner.SafelyKillProcess(key);
        }
    }
}
