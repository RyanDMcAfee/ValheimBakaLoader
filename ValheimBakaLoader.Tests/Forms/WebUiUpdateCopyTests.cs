using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using ValheimBakaLoader.Tests.Tools;
using Xunit;

namespace ValheimBakaLoader.Tests.Forms
{
    /// <summary>
    /// The run-time half of the Hearth: the app bar, the status card, the Upkeep card's
    /// own sentences, and the four surfaces that talk about an update - the BakaLoader
    /// update dialog, the launch guard, the Valheim server update, and the condition bar
    /// they all report into. Their words used to be English literals inside app.js and
    /// are now catalog ids.
    /// <para>
    /// WebUiStaticCopyTests holds the static half of the same idea, for the whole page at
    /// once. This file is what a general gate cannot be: the inventory of which run-time
    /// sentences are keyed, which are deliberately still composed in code, and the three
    /// decisions inside those keys that nothing else would notice going wrong - the plain
    /// register of a sentence the terminology switch rewords, the rune a toast leads with,
    /// and the ids two surfaces share on purpose.
    /// </para>
    /// <para>
    /// And the defect this migration introduced and closed: app.js paints while it is
    /// still being evaluated, the catalog is fetched, so a T() call on that road answers
    /// with its own id. The gate for it is <c>scripts/i18n/check_first_frame.py</c>, run
    /// here over the shipped tree and then over one deliberately broken copy per rule.
    /// </para>
    /// </summary>
    public class WebUiUpdateCopyTests : IDisposable
    {
        private static string AppJs() => AppSourceTree.Web("app.js");

        private static string FirstFrameGate() =>
            RepoScript.At("scripts", "i18n", "check_first_frame.py");

        private readonly List<string> _scratch = new();

        public void Dispose()
        {
            foreach (var folder in _scratch)
            {
                try { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
                catch (IOException) { /* a scanner still holding a temp folder */ }
            }
        }

        /// <summary>The shipped app.js with one edit, written somewhere throwaway. The edit
        /// has to bite: a fixture that quietly failed to change anything would make every
        /// assertion below meaningless.</summary>
        private string Fixture(string find, string replace)
        {
            var source = AppJs();
            Assert.Contains(find, source);
            var folder = Path.Combine(Path.GetTempPath(), "vbl-firstframe-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            _scratch.Add(folder);
            var path = Path.Combine(folder, "app.js");
            File.WriteAllText(path, source.Replace(find, replace), new UTF8Encoding(false));
            return path;
        }

        private static Dictionary<string, JsonElement> Catalog()
        {
            using var document = JsonDocument.Parse(AppSourceTree.Web("i18n/en.json"));
            var map = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
            foreach (var entry in document.RootElement.GetProperty("keys").EnumerateObject())
                map[entry.Name] = entry.Value.Clone();
            return map;
        }

        private static string Field(JsonElement entry, string name) =>
            entry.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
                ? value.GetString()
                : null;

        /// <summary>
        /// Where app.js first asks for this id, whichever way it asks: <c>T("id")</c> for a
        /// sentence that stands on its own, <c>T("id",{...})</c> for one that names slots.
        /// Minus one when nothing asks for it. Written once here because a rule that only
        /// knew the first shape would quietly stop covering every sentence with a value in
        /// it, which is the half of the catalog a translator needs most.
        /// </summary>
        private static int AskedAnyhow(string source, string id)
        {
            var bare = source.IndexOf("T(\"" + id + "\")", StringComparison.Ordinal);
            var withParams = source.IndexOf("T(\"" + id + "\",", StringComparison.Ordinal);
            if (bare < 0) return withParams;
            if (withParams < 0) return bare;
            return Math.Min(bare, withParams);
        }

        // ------------------------------------------------- A. the inventory of the surfaces

        /// <summary>
        /// Every prefix this slice owns, with the surface it belongs to. A key under one of
        /// these is run-time copy: app.js asks for it by id, and the walker must never also
        /// write it, because an element the walker fills and app.js overwrites is a sentence
        /// with two owners and the loser is whichever ran second.
        /// </summary>
        public static IEnumerable<object[]> Prefixes() => new[]
        {
            new object[] { "hearth.appbar.", 14 },
            new object[] { "hearth.card.", 20 },
            new object[] { "hearth.upkeep.auto_update.gated.", 2 },
            new object[] { "hearth.upkeep.hexium.", 4 },
            // 29 with the sentence for a release whose asset did not arrive whole. That case
            // used to be worded "BakaLoader is already on the newest release it can see",
            // which is a false statement about the host's machine and contradicts the pill on
            // the same screen naming the newer version.
            new object[] { "appupd.", 29 },
            // 25 with the held-start toast, which used to glue "Start held · " in front of
            // the sentence guardBody already built and now asks for one key that carries it.
            new object[] { "guard.", 25 },
            // 30, not 29: the pre-update world copy's refusal joined this family when the
            // remaining TT() sites were keyed. 35 once the composed ones came with it, and
            // 36 with the world-copy toast that counts the worlds it copied aside.
            new object[] { "srvupd.", 36 },
            // 41 with the six 1.2.9 added for the save folder an older build left behind: the
            // row's heading, its three bodies (one per shape on disk, and the third is the one
            // with the real loss in it, a destination folder that is THERE and holds no worlds),
            // the button, and the toast after a move. The refusals behind that button are
            // paths.stray.reason.*, named after the RPC that raises them the way every other
            // host refusal in HOST_SENTENCES is, and that family is reached by id through that
            // table rather than by a T() call, which is what this rule means by run-time copy.
            // 45 after the second read of that row. A fourth body, for worlds in MORE than one
            // old folder, which an install launched from two different working directories can
            // have and which used to be told about one of the two and nothing about the other.
            // And three for Check again: the button, and the two answers a press can have, a
            // disk with nothing left to say and a disk that has not changed. The row never goes
            // away on its own, so it owes the host a press that asks now, and a press that
            // redraws the identical row owes them a word for what it found.
            // 51 with the three for a followed Gale profile that moved: the row's title, its
            // counts, and Review.
            // 52 with Dismiss counting down on the mod updates row while it stands in Mods
            // (1.3.4, issue 36): "Dismiss ({seconds})".
            new object[] { "cond.", 52 },
        };

        [Theory]
        [MemberData(nameof(Prefixes))]
        public void Every_run_time_key_is_asked_for_by_app_js_and_by_nothing_else(string prefix, int howMany)
        {
            var source = AppJs();
            var html = AppSourceTree.Web("index.html");
            var mine = Catalog().Keys.Where(id => id.StartsWith(prefix, StringComparison.Ordinal))
                                     .OrderBy(id => id, StringComparer.Ordinal).ToList();

            Assert.Equal(howMany, mine.Count);
            foreach (var id in mine)
            {
                // Either shape: a sentence that stands on its own, and one that names
                // slots. Half of this family carries a value now, so a rule that only knew
                // T("id") would have stopped covering the half a translator needs most.
                Assert.True(AskedAnyhow(source, id) >= 0, "app.js never asks for " + id);
                Assert.DoesNotContain("data-i18n=\"" + id + "\"", html);
                Assert.DoesNotContain("data-i18n-title=\"" + id + "\"", html);
                Assert.DoesNotContain("data-i18n-placeholder=\"" + id + "\"", html);
                Assert.DoesNotContain("data-i18n-aria=\"" + id + "\"", html);
            }
        }

        /// <summary>
        /// The composed-message pass landed on these surfaces, so what was a list of
        /// fragments is now a list of whole sentences with named slots. Each one is pinned
        /// by the id it became AND by the fragment no longer being spelled out, because a
        /// key that exists while the old concatenation also still runs is two sentences
        /// where the host reads one.
        /// </summary>
        [Fact]
        public void The_fragments_these_surfaces_composed_are_whole_sentences_now()
        {
            var source = AppJs();
            var catalog = Catalog();
            foreach (var (fragment, id) in new[]
            {
                ("\" online\"", "hearth.appbar.players.value"),          // the app bar's player count
                ("\"last ran Valheim \"", "hearth.card.version.last"),   // the status card's version
                ("\"ready\"", "appupd.side.line"),                       // the sidebar version line
                ("\"is ready\"", "appupd.modal.title"),                  // the dialog's own title
                ("\"a build it has not recorded\"", "guard.build.from.unknown"),
                ("\"Steam is downloading: \"", "srvupd.phase.downloading.progress"),
                ("\"no reason was given\"", "srvupd.failed.reason.fallback"),
                ("\"The update did not finish · \"", "srvupd.failed.toast"),
                ("\"The update did not finish: \"", "cond.launch.update_failed"),
                ("\"The server could not write the world to disk\"", "cond.save.msg"),
                ("\" is available.\"", "cond.appupd.body.version"),
            })
            {
                Assert.DoesNotContain("TT(" + fragment + ")", source);
                Assert.True(catalog.ContainsKey(id), "the catalog has no " + id);
                Assert.True(AskedAnyhow(source, id) >= 0, "app.js never asks for " + id);
            }

            // The rules drawn across the chronicle are the Saga's own chrome rather than a
            // line the server wrote, so they are catalog sentences with named slots like the
            // rest. What stays English by decision is the LINES: every logLine body is still
            // written where it is read, and the session rule's own timestamp is still the
            // host's locale rather than a second clock.
            Assert.Contains("logDivider(T(\"saga.divider.session\",", source);
            Assert.Contains("{name:S.profileName||T(\"saga.divider.session.unnamed\")", source);
            Assert.Equal("session · {name} · {when}", Field(catalog["saga.divider.session"], "lore"));
            Assert.Contains("logLine(\"ok\",\"[BakaLoader] start requested · profile \"", source);
        }

        // ------------------------------------------- B. the three decisions inside the keys

        /// <summary>
        /// The five sentences the plain-terminology switch rewords, in both registers.
        /// <para>
        /// The first two were written by hand rather than by the old swap table, which is
        /// the change this row pair records. The swap turned both "Douse" and "hearth"
        /// into the same word, so the tooltip a host with plain wording on used to read
        /// was "Stop the server: stops the server", and the start one matched it. Each
        /// now says the thing the Norse half says poetically: stopping saves the world on
        /// the way down, which is what ValheimServer.Stop does, and starting ends with a
        /// server players can join. The other three are still exactly what the swap
        /// produced, because those three read correctly.
        /// </para>
        /// </summary>
        [Fact]
        public void The_sentences_the_plain_switch_rewords_carry_the_wording_it_produces()
        {
            var catalog = Catalog();
            foreach (var (id, lore, plain) in new[]
            {
                ("hearth.appbar.lifecycle.stop.title",
                 "Douse the hearth: stops the server",
                 "Stop the server. The world is saved on the way down"),
                ("hearth.appbar.lifecycle.start.title",
                 "Kindle the hearth: starts the server",
                 "Start the server. Players can join once it has finished loading"),
                ("hearth.card.state.stopping",
                 "STOPPING · dousing the embers", "STOPPING · shutting down"),
                ("hearth.card.state.stopped",
                 "STOPPED · embers doused", "STOPPED"),
                ("guard.note.backup",
                 "A backup copies every world in this server's save folder aside first, and the Barrow can put one back.",
                 "A backup copies every world in this server's save folder aside first, and the backup manager can put one back."),
            })
            {
                Assert.True(catalog.ContainsKey(id), "the catalog lost " + id);
                Assert.Equal(lore, Field(catalog[id], "lore"));
                Assert.Equal(plain, Field(catalog[id], "plain"));
            }
        }

        /// <summary>
        /// A sentence that leads with a rune carries that rune in its mark field so the
        /// composed-message pass can fold the two together without going back to the call
        /// site to find out which glyph it was. Until then the call site still prints it,
        /// so the two have to agree: this reads the LAST glyph literal printed before the
        /// call and matches it against the field.
        /// <para>
        /// It reads the glyph rather than the word toast( because the field is not only a
        /// toast's any more: the Waystone wizard's four status lines and the Herald
        /// wizard's password warning lead with one too, and they are written into an
        /// element rather than shown as a toast. Anchoring on toast( would have meant
        /// either leaving those entries unmarked or letting them go unchecked.
        /// </para>
        /// </summary>
        [Fact]
        public void Every_marked_sentence_carries_the_rune_its_call_site_prints()
        {
            var source = AppJs();
            var catalog = Catalog();
            // Either shape of the call: T("id") for a sentence that stands on its own, and
            // T("id",{...}) for one with values in named slots. A toast that interpolates a
            // version or a mod name still leads with a rune, so the second shape counts here
            // exactly as the first does.
            var marked = catalog.Where(pair => Field(pair.Value, "mark") != null)
                                .Select(pair => pair.Key)
                                .Where(id => AskedAnyhow(source, id) >= 0)
                                .OrderBy(id => id, StringComparer.Ordinal).ToList();

            // Every entry that carries a mark is asked for by app.js: a mark on a sentence
            // nothing prints would be a rune waiting to appear out of nowhere.
            Assert.Equal(catalog.Count(pair => Field(pair.Value, "mark") != null), marked.Count);
            // 179 after the Directories work: the BepInEx hall brought the row's own three,
            // the pack-installed note on a pasted link, the first-start question's two
            // answers, the address box with nothing in it and the maintenance switch either
            // way, the world copy brought its two, the real one and the preview one, and
            // Browse brought the one the preview shows instead of a file picker.
            // 186 after the kill sweep learned to read the server's answer: the one
            // "unleashed" toast that fired on delivery is gone, and in its place are the
            // seven endings baka_killall can actually have (finished, finished with nothing
            // slain, still walking, already running, stopped part way, said nothing at all,
            // and a shape this version cannot read) plus the refusal that the world save
            // shares with it.
            // 188 after the kick learned to read the server's answer the same way: the one
            // sentence a kick can now say that it never could before is that nobody of that
            // name or id is on the server. The other three endings it reads (a refusal, an
            // answer with nothing in it, a shape this version has not met) are worded from
            // entries the sweep already owns.
            // 192 after the loader learned to say what a write actually came to. Five
            // endings used to share one "BepInEx is in place": a write that moved the
            // version and named where the files it replaced went, a saved copy put back, a
            // pack that was already the current one, and an adoption that wrote nothing but
            // the note now each have their own.
            // 193 after the one promise on the way in that the write cannot always keep: the
            // host's doorstop_config.ini is kept, unless the new pack changes the loader
            // generation, and then theirs goes into the backup. The question and the Upkeep
            // note now carry that exception, and this is the sentence that says afterwards
            // that it was the write it happened on.
            // The number is the gate: a new toast whose rune is spelled at the call site
            // and nowhere else lands here.
            // 195 after issue 18: the difficulty half of Save Config can be refused on its
            // own and now says so, and a scan that does not answer inside a minute is given
            // up on and says that.
            // 203 with the eight the cleanse answers with: the six things the server can
            // say back, the shape this version has not met, and the browser preview.
            // 206 once the cleanse was sliced: a sweep that stopped part way because
            // somebody connected, a sweep that is still walking, and the one the window says
            // when it has waited ten minutes and stopped asking.
            // 208 with the two answers the sliced sweep made reachable: a second press
            // while one is already walking, and a status verb that says nothing is running
            // because the server restarted while the window was waiting.
            // 210 with the two the second pass over 1.2.4 added: a scan that could not read
            // Thunderstore now has a toast of its own rather than raising the failed panel's
            // whole paragraph, and a wait that ends because the server stopped answering is
            // said in its own words instead of being worded as the ten-minute ceiling.
            // 216 with the six 1.2.6 added: four for the armed one-shot cleanse (armed, put
            // down, it landed, it was turned away) and two for Text size (chosen, and the
            // browser preview where only the map's own labels can follow it).
            // 217 with the one 1.2.7 added: a language pack updated in place. A host holding a
            // pack cut for an older release can fetch the newer one from the globe now, and a
            // pack that lands for a language the window is NOT reading cannot say so by
            // switching to it, so it says so in a toast.
            // 219 with the two 1.2.9 added: the save folder was moved, and a save that
            // pointed a running server's worlds somewhere else.
            // 221 with the two the second read of that row added: the two answers Check again
            // can have, a disk with nothing left to say and a disk that has not changed.
            // 228 with the seven the ground sweep answers with: cleared some, cleared nothing,
            // still walking, already running, stopped part way with and without its counts, and
            // a Commander too old to know the verb.
            // 229 with the one the Mod folder button says in the browser preview, where there is
            // no Explorer to open.
            // 230 with the one the Refresh press in the Mods head says in the browser preview,
            // where there is no plugins folder to read.
            // 234 with the four a followed Gale profile says: Check now in the browser preview,
            // a walk that put every ticked mod in, one that put some in, and nothing ticked.
            // The two reasons a walk stops part way carry no mark of their own: they are also
            // the failed row's words, and the toast that prints them leads with its own rune.
            // 239 with the five 1.2.14's sweep results added: the ground sweep's toast that
            // leads with the kept-near count when that is the larger one, and the four endings
            // of the page's wait on a started sweep (still walking, still walking at ten
            // minutes, nothing running because the server restarted, and the server no longer
            // answering).
            // 241 with the two summaries a Gale walk ends on when a pinned build is no longer on
            // Thunderstore: they count the ones that landed and the ones that were not available.
            // The sentence for the build itself carries no mark: it is also the failed row's
            // words, and the toast that prints it leads with its own rune.
            // 246 with 1.2.15's five: a mod switched off, switched on, a switch the host side
            // refused, the preview's note that switching happens in the app, and a realm chip's
            // new look saved.
            // 250 with 1.2.16's four for the Gale dialog's Apply configs: written with some
            // replaced (naming the backup folder), written all new, nothing ticked, and
            // everything ticked already the same. A write that stopped at a file and the
            // apply's refusals carry no mark of their own: one helper words them all, and the
            // toast that prints its answer leads with its own rune.
            // 252 with 1.2.16's two for Make a test copy: the character copied, and the Settings
            // listing switch of a test copy refusing to move. The copy's refusals carry no mark of
            // their own: they come back as host sentences, and the toast that prints them leads
            // with its own rune.
            // 256 with 1.2.16's four for what a mod needs: fetching the ticked dependencies, all
            // of them in, some of them in, and nothing ticked. The walk's refusals carry no mark
            // of their own: one helper words them, and the toast that prints it leads with its
            // own rune.
            // 257 with 1.2.16's one for the Herald per realm: the wizard refusing to set up a realm
            // that is no longer the one on screen.
            // 258 with 1.2.16's one for a forum channel: the remove toast saying the forum post
            // stays in Discord with the news in it.
            // 256 with 1.3.0's Gale dialog: one button installs the mods and writes the configs,
            // so the two toasts for pressing Install or Apply configs with nothing ticked are gone
            // (the button is off until something is ticked).
            // 257 with 1.3.0's toast for mods taken back from a test copy: how many came over and
            // where what this realm had of them was moved.
            // 258 with 1.3.1's one for a Gale walk that found builds Hexium has (issue 30): how
            // many wait on their own Install from Hexium in the review.
            // 261 with 1.3.2's three for a zip on this PC (issue 32): reading it, installing it,
            // and Check this mod on a copy that came from one.
            // 266 with 1.3.2's five for switching ticked mods in one go (issue 33): all switched
            // off, all switched on, some left as they were, nothing needing it, and a batch the
            // host refused whole.
            // 267 with 1.3.4's toast for a test character that replaced its earlier copy, naming
            // the backup (issue 36-5).
            Assert.Equal(267, marked.Count);

            // A one-character string literal of a glyph, followed by the space that always
            // rides with it: "ᛊ ". The two shapes in the page are toast("ᛊ "+T(id)) and the
            // same pair inside a ternary, so the nearest one before the call is the one
            // printed either way.
            var glyph = new Regex("\"([^\\x00-\\x7F]) \"", RegexOptions.Compiled);
            foreach (var id in marked)
            {
                var call = AskedAnyhow(source, id);
                var window = source.Substring(Math.Max(0, call - 160), Math.Min(160, call));
                var printed = glyph.Matches(window).Cast<Match>().LastOrDefault();
                Assert.True(printed != null, id + " carries a mark but nothing prints a glyph before it");
                Assert.Equal(Field(catalog[id], "mark"), printed.Groups[1].Value);
            }
        }

        /// <summary>
        /// "Update finished." is the one sentence that is both, so it carries no mark: the
        /// progress bar prints it with no rune and the toast beside it prints one. A mark
        /// on it would put a rune in the bar the day the pass starts using the field.
        /// </summary>
        [Fact]
        public void The_sentence_that_is_both_a_bar_line_and_a_toast_carries_no_rune()
        {
            var catalog = Catalog();
            Assert.Equal("Update finished.", Field(catalog["srvupd.phase.finished"], "lore"));
            Assert.Null(Field(catalog["srvupd.phase.finished"], "mark"));
            Assert.Contains("if(k===\"finished\") return T(\"srvupd.phase.finished\");", AppJs());
            Assert.Contains("T(\"srvupd.done.starting.toast\"):T(\"srvupd.phase.finished\")", AppJs());
        }

        /// <summary>
        /// The ids two surfaces share. The launch guard asks its question in a modal when
        /// the host is watching and in the condition bar when they were not, and both have
        /// to say the same words: that is the whole reason guardBody exists. Pinned by count
        /// so a later edit that wants to word one of them differently has to fork the id
        /// here rather than quietly let the two drift.
        /// </summary>
        [Fact]
        public void The_ids_two_surfaces_share_are_shared_on_purpose()
        {
            var source = AppJs();
            foreach (var (id, times) in new[]
            {
                ("guard.btn.not_now", 4),          // both guard button sets, the bar, and the Gale dialog
                ("guard.btn.open_steam", 2),       // the modal's link and the bar's button
                ("guard.btn.backup_and_start", 2),
                ("guard.btn.start_anyway", 2),
                ("guard.btn.start_no_backup", 2),
                ("guard.note.backup", 2),          // the guard, and the update's own prompt
                ("cond.btn.open_log", 4),          // a failed save, a crash, a missing plugin, a stop with no save
                ("srvupd.row.title", 2),           // the row's title and its stopped button
                ("srvupd.phase.finished", 2),      // the bar line and the toast
            })
            {
                Assert.Equal(times, Regex.Matches(source, @"(?<![A-Za-z0-9_$])T\(""" + Regex.Escape(id) + @"""\)").Count);
            }
        }

        // ------------------------------------- C. the copy painted before the catalog lands

        /// <summary>
        /// The shipped tree, through the gate the copy gate runs.
        /// </summary>
        [Fact]
        public void The_shipped_page_paints_no_catalog_id_on_the_first_frame()
        {
            var said = RepoScript.Run(RepoScript.Python(), FirstFrameGate());
            Assert.True(said.Ok, "app.js paints an id before the catalog arrives:\n" + said);
            Assert.Contains("TOTAL 0", said.Output);
        }

        /// <summary>
        /// The repaint itself, said in app.js rather than only in the gate: the boot walk
        /// runs it, and only when a catalog actually landed. Repainting after a failed
        /// fetch would put ids over the English every static element still carries.
        /// </summary>
        [Fact]
        public void The_boot_repaints_the_dynamic_copy_only_when_the_words_arrived()
        {
            var source = AppJs();
            Assert.Contains("if(ok){try{repaintBootCopy();}catch(_){}}", source);
            Assert.Contains("function repaintBootCopy(){", source);
            foreach (var painter in new[]
            {
                "renderHearth", "syncUpkeepGates", "renderSideVer",
                "renderAppUpdatePill", "rerenderConditions",
            })
            {
                Assert.Contains("try{" + painter + "();}catch(_){}", source);
            }
        }

        /// <summary>
        /// The condition bar cannot be repainted by drawing it again: setCondition stores
        /// the SENTENCE, so renderConditionBar would only re-draw words already chosen. So
        /// every raiser hands in an `again` closure over its own arguments and
        /// rerenderConditions replays them. This was not theoretical: the preview raises the
        /// BakaLoader-update row while app.js is still being evaluated, and before this the
        /// bar came up reading "cond.appupd.title" on every load.
        /// </summary>
        [Fact]
        public void Every_condition_hands_the_bar_a_way_to_build_itself_again()
        {
            var source = AppJs();
            foreach (var again in new[]
            {
                "again:renderLaunchHold,",
                "again:renderServerUpdate,",
                "again:()=>conditionSaveFailed(ms),",
                "again:()=>conditionBackupFailed(err),",
                "again:()=>conditionCrashed(),",
                "again:()=>conditionPluginFailures(fails,status),",
                "again:()=>conditionModUpdates(n),",
                "again:()=>conditionRestartPending(on,sig),",
                "again:()=>conditionAppUpdate(APP_UPDATE_V),",
            })
            {
                Assert.Contains(again, source);
            }

            // One per setCondition call, so a condition added later without one is visible.
            Assert.Equal(
                Regex.Matches(source, @"(?<![A-Za-z0-9_$])setCondition\(").Count - 1,   // minus the declaration
                Regex.Matches(source, @"^\s*again\s*:", RegexOptions.Multiline).Count);
            Assert.Contains("if(cond&&typeof cond.again===\"function\"){try{cond.again();}catch(_){}}", source);
        }

        /// <summary>A boot that never repaints is refused.</summary>
        [Fact]
        public void A_boot_that_never_repaints_is_refused()
        {
            var said = RepoScript.Run(RepoScript.Python(), FirstFrameGate(),
                Fixture("    if(ok){try{repaintBootCopy();}catch(_){}}\n", ""));
            Assert.False(said.Ok, "a page that never repaints its copy passed:\n" + said);
            Assert.Contains("never calls repaintBootCopy", said.Output);
        }

        /// <summary>A repaint that runs whatever the fetch did is refused: it would paint
        /// ids over the English a failed fetch leaves standing.</summary>
        [Fact]
        public void A_repaint_that_runs_after_a_failed_fetch_is_refused()
        {
            var said = RepoScript.Run(RepoScript.Python(), FirstFrameGate(),
                Fixture("if(ok){try{repaintBootCopy();}catch(_){}}", "try{repaintBootCopy();}catch(_){}"));
            Assert.False(said.Ok, "an unconditional repaint passed:\n" + said);
            Assert.Contains("not held behind ok", said.Output);
        }

        /// <summary>A painter dropped from the repaint is refused, by the name of the
        /// function that actually asks for the words.</summary>
        [Fact]
        public void A_painter_dropped_from_the_repaint_is_refused()
        {
            var said = RepoScript.Run(RepoScript.Python(), FirstFrameGate(),
                Fixture("try{renderHearth();}catch(_){}", "/* dropped */"));
            Assert.False(said.Ok, "a Hearth that is never repainted passed:\n" + said);
            // renderHearth asks for its own words now: the preview arm of the card says
            // STOPPED and names the two lifecycle buttons out of the catalog, so the gate
            // names the painter itself as well as the pill under it.
            Assert.Contains("renderHearth paints", said.Output);
            Assert.Contains("renderUpdatePill", said.Output);
            // renderAppBar is the one helper under the Hearth the gate does NOT name any
            // more, and rightly: the roster repaint reaches it too, so dropping the Hearth
            // no longer leaves the app bar showing ids. A second owner is the difference
            // between a helper that is covered and one that only looked covered.
            Assert.DoesNotContain("renderAppBar", said.Output);
        }

        /// <summary>And the same one level down, where a painter's helper would hide.
        /// renderEditBar is the case: nothing calls it at column zero, goPage does, and
        /// goPage runs while app.js is still being evaluated. Drop it from the repaint and
        /// the words it asks for are the first frame's, so the gate has to say so.</summary>
        [Fact]
        public void A_helper_under_an_unrepainted_painter_is_refused()
        {
            var said = RepoScript.Run(RepoScript.Python(), FirstFrameGate(),
                Fixture("  try{renderEditBar()?.catch(()=>{});}catch(_){}", "  /* dropped */"));
            Assert.False(said.Ok, "a first-frame T() call passed:\n" + said);
            Assert.Contains("renderEditBar", said.Output);
        }

        /// <summary>The copy gate runs it, so a commit that never opens this suite still
        /// cannot land a page that paints an id.</summary>
        [Fact]
        public void The_copy_gate_runs_the_first_frame_check()
        {
            Assert.Contains("check_first_frame.py",
                File.ReadAllText(RepoScript.At("scripts", "copy-gate", "copy_gate.sh")));
        }
    }
}
