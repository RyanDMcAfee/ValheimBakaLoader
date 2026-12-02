using System;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using ValheimBakaLoader.Forms;
using ValheimBakaLoader.Game;
using ValheimBakaLoader.Tests.Tools;
using Xunit;

namespace ValheimBakaLoader.Tests.Game
{
    /// <summary>
    /// Reduce motion (issue 37): one switch in Settings > App, saved as reduceMotion in
    /// userprefs.json, off by default, and handed to the page before its first frame. A host
    /// watching the window over a remote desktop keeps it in front and visible, so none of the
    /// automatic parks ever fire for them; this switch is the only way they get a still window.
    /// </summary>
    public class UserPreferencesReduceMotionTests
    {
        [Fact]
        public void It_is_off_by_default()
        {
            Assert.False(UserPreferences.GetDefault().ReduceMotion);
        }

        [Fact]
        public void It_round_trips_through_the_file_under_its_own_key()
        {
            var prefs = UserPreferences.GetDefault();
            prefs.ReduceMotion = true;

            var json = JObject.Parse(JsonConvert.SerializeObject(prefs.ToFile()));
            Assert.True(json.Value<bool>("reduceMotion"));

            var restored = UserPreferences.FromFile(JsonConvert.DeserializeObject<UserPreferencesFile>(json.ToString()));
            Assert.True(restored.ReduceMotion);

            prefs.ReduceMotion = false;
            Assert.False(UserPreferences.FromFile(prefs.ToFile()).ReduceMotion);
        }

        /// <summary>
        /// A userprefs.json written by 1.3.3 or earlier has no reduceMotion key. It reads as off,
        /// and the neighbours written before the key existed keep their values.
        /// </summary>
        [Fact]
        public void An_old_file_without_the_key_reads_as_off()
        {
            var old = JsonConvert.DeserializeObject<UserPreferencesFile>(
                "{\"startMinimized\":true,\"plainTerminology\":true,\"darkMode\":true}");

            var restored = UserPreferences.FromFile(old);

            Assert.False(restored.ReduceMotion);
            Assert.True(restored.StartMinimized);
            Assert.True(restored.PlainTerminology);
        }

        [Fact]
        public void The_first_frame_hint_says_still_or_nothing()
        {
            Assert.Equal("window.BAKA_STILL=true;", BlendWindow.MotionHintScript(true));
            Assert.Null(BlendWindow.MotionHintScript(false));
        }

        /// <summary>
        /// The hint is registered before the page is navigated to, beside the language, or the
        /// first frame would already be moving by the time it was said.
        /// </summary>
        [Fact]
        public void The_hint_is_handed_over_before_the_page_is_navigated_to()
        {
            var window = AppSourceTree.Read("ValheimBakaLoader", "Forms", "BlendWindow.cs");

            Assert.Contains("MotionHintScript(UserPrefsProvider.LoadPreferences()?.ReduceMotion == true)", window);
            Assert.Contains("await core.AddScriptToExecuteOnDocumentCreatedAsync(script);", window);
            var announceAt = window.IndexOf("await AnnounceMotionToPageAsync(core);", StringComparison.Ordinal);
            var navigateAt = window.IndexOf("core.Navigate($\"https://{VirtualHost}/index.html\");", StringComparison.Ordinal);
            Assert.True(announceAt > 0 && navigateAt > announceAt,
                "the Reduce motion hint is registered after the page is navigated to");
        }

        /// <summary>
        /// The App tab posts every switch on it together. The save takes this key only when it
        /// is a real true or false, so a stray value cannot throw the rest of the save away, and
        /// the read hands it back to the page under the name the page asks for.
        /// </summary>
        [Fact]
        public void The_save_takes_only_a_boolean_and_the_read_hands_it_back()
        {
            var bridge = AppSourceTree.Read("ValheimBakaLoader", "Forms", "BlendWindow.Bridge.cs");

            Assert.Contains("Apply(\"ReduceMotion\", v =>", bridge);
            Assert.Contains("if (v.Type == JTokenType.Boolean) prefs.ReduceMotion = v.Value<bool>();", bridge);
            Assert.Contains("prefs.ReduceMotion,", bridge);
        }
    }
}
