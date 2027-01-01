// MSFSBA in-page agent for the COWS DA40's Working Title G1000 - BOTH displays.
//
// The flight values (airspeed, altitude, vertical speed, heading) are not scraped: they are
// stock SimVars MSFSBA already reads, and the DOM is a far worse source for them. The
// airspeed box is a scroller, so its textContent is the whole digit strip
// ("210987654321 123456789012-2109876543210...") rather than the value. The speed tape (A.speedTape)
// is read from the instrument's own data source for the same reason.
//
// One agent file serves the PFD and the MFD, because CoherentDisplayClient installs one
// agent per view. A.side() decides which by the instrument element, and A.rows() renders the
// half that view actually has, so neither window reports the other's empty selectors as missing.
//
// Installed once per connection under window.__MSFSBA_DA40G1000.
(function () {
    var A = {};

    A.VERSION = 41;

    function visible(el) {
        if (!el) return false;
        var s = window.getComputedStyle(el);
        if (s.display === "none" || s.visibility === "hidden") return false;
        var r = el.getBoundingClientRect();
        return r.width > 0 && r.height > 0;
    }

    // ⚠️ Never read text with textContent: it includes what the screen is hiding.
    //
    // Every G1000 editable field keeps TWO copies of its value in the DOM - the edit-mode
    // one and the display one - and hides whichever is not in use. Aux System Setup's
    // Minimum Length, for example:
    //
    //     DIV.number-input
    //       DIV.number-input-active   "03000FT"   display:none
    //       DIV.number-input-inactive "3000FT"    shown
    //
    // which textContent reads as the same number twice, once in a zero-padded edit form the
    // pilot cannot see. Same shape wherever a field can be typed into, which is most of the
    // setup and waypoint pages.
    //
    // The walk REJECTS a hidden element, which skips its whole subtree and costs one style
    // lookup per element rather than one per text node.
    function walkVisibleText(el, push) {
        if (!el) return;
        var w = document.createTreeWalker(el,
            NodeFilter.SHOW_ELEMENT | NodeFilter.SHOW_TEXT, {
                acceptNode: function (n) {
                    if (n.nodeType !== 1) return NodeFilter.FILTER_ACCEPT;
                    var st;
                    try { st = window.getComputedStyle(n); }
                    catch (e) { return NodeFilter.FILTER_SKIP; }
                    if (st.display === "none" || st.visibility === "hidden" ||
                        parseFloat(st.opacity) === 0) return NodeFilter.FILTER_REJECT;
                    // Descend into it, but the element itself is not text.
                    return NodeFilter.FILTER_SKIP;
                }
            }, false);
        var n;
        while ((n = w.nextNode())) push(n.nodeValue || "");
    }

    function text(el) {
        if (!el) return "";
        // textContent concatenates with no separator; this reproduces that exactly, minus
        // whatever the screen is hiding.
        var buf = "";
        walkVisibleText(el, function (t) { buf += t; });
        return buf.replace(/\s+/g, " ").trim();
    }

    // textContent CONCATENATES with no separator, so a pane full of little spans reads
    // back as "Timer0:00:00UpStart?VNE172KT On". Collecting the text NODES and joining
    // them with a space is what turns that into "Timer 0:00:00 Up Start? VNE 172 KT On".
    function spacedText(el) {
        if (!el) return "";
        var parts = [];
        walkVisibleText(el, function (raw) {
            var t = raw.replace(/\s+/g, " ").trim();
            if (t) parts.push(t);
        });

        // Join with a space BETWEEN WORDS but not inside a number. The G1000 renders a
        // clock and a scrolling readout as one span per character, so a blanket space
        // turns 0:00:00 into "0 : 0 0 : 0 0" - unreadable as a time. Two adjacent
        // digit-ish characters belong to one value; anything else gets the space.
        var out = "";
        for (var i = 0; i < parts.length; i++) {
            if (!out) { out = parts[i]; continue; }
            var a = out.charAt(out.length - 1);
            var b = parts[i].charAt(0);
            // Two adjacent digit-ish characters belong to one value. Punctuation binds
            // too: the G1000 renders a unit list one span per token, and a blanket space
            // would make "Feet(FT,FPM)" into "Feet( FT,FPM )".
            //
            // A dash is NOT glue (DA40G-12), however date-like "31 - AUG - 26" looks: the
            // CAS alert window's "PITOT HT OFF - Pitot heat is off." uses it to separate the
            // abbreviation from its meaning.
            // \u26A0\uFE0F The degree sign glues to its number, and after it only to a unit letter
            // (\u00B0C, \u00B0F, \u00B0M, \u00B0T). Gluing whatever follows it welds the next field on: the VNV
            // box would read "FPA -3.0\u00B0VS REQ", the reference VOR "GRZ 116.00229\u00B015.0 NM".
            var glue = (/[0-9.:]/.test(a) && /[0-9.:]/.test(b)) ||
                       /[([]/.test(a) || /[)\],.]/.test(b) ||
                       (/[\u00B0]/.test(a) && /^[CFMT](?![A-Za-z])/.test(parts[i])) ||
                       /[\u00B0]/.test(b);
            out += (glue ? "" : " ") + parts[i];
        }

        // A field the pilot has not filled in renders as a row of underscores. "blank"
        // is what that means, and it is one word instead of five. An unset TIME is
        // "__:__" - underscore runs with a separator BETWEEN them - so the separators are
        // swallowed into the same match; matching the runs alone gives "blank :blank", which
        // reads as two empty fields.
        // The same field can be blanked with DASHES instead ("--:--" for an unset time
        // offset), so both placeholder characters are collapsed. A single dash between
        // two words is not a placeholder and must survive - "31-AUG-26" is a date - which
        // is why each alternative needs a RUN of at least two of its own character.
        return out.replace(/_(?:[\s:.\/-]*_)+/g, "blank")
                  .replace(/-(?:[\s:.\/]*-)+/g, "blank")
                  .replace(/\s+/g, " ").trim();
    }

    // The first match is not always the one on screen (DA40G-14).
    //
    // The G1000 keeps more than one copy of several of its blocks in the DOM — a full-width
    // one and a half-width one for the split layouts — and only one is ever rendered. A
    // plain querySelector takes whichever comes first in document order, which on this
    // aeroplane is the HIDDEN one: the PFD carries TWO ".cas-display" blocks of 32 rows each,
    // and the first is display:none with stale content, so reading it says "CAS messages:
    // none" over standing failures.
    //
    // So anything that can plausibly be duplicated is looked up through here.
    function firstVisible(sel, root) {
        var all = (root || document).querySelectorAll(sel);
        for (var i = 0; i < all.length; i++) {
            if (visible(all[i])) return all[i];
        }
        return null;
    }

    /// The aeroplane marks something as not-shown under MORE THAN ONE NAME, and they
    /// differ by a single letter: "hide-element" AND "hidden-element" both occur on the
    /// MFD. Neither uses display:none, so their CHILDREN still pass an offsetParent
    /// visibility test, and a reader that knows only one of the two names silently reads
    /// the other aloud.
    ///
    /// To look for a new marking, run tools/g1000-class-inventory.js: it lists every class
    /// token the instrument uses that this agent does not mention.
    function isMarkedHidden(el) {
        var parts = classList(el);
        for (var i = 0; i < parts.length; i++) {
            if (parts[i] === "hide-element" || parts[i] === "hidden-element") return true;
        }
        return false;
    }

    // ⚠️ classList() returns an ARRAY, so its indexOf is an EXACT-token search. That is
    // right for a whole class name ("cyan", "hide-element") and WRONG for a partial one:
    // classList(e).indexOf("row") never matches "mfd-system-setup-row-right", because no
    // token IS "row". Use this when the class is a FRAGMENT.
    function hasClassContaining(el, fragment) {
        var parts = classList(el);
        for (var i = 0; i < parts.length; i++) {
            if (parts[i].indexOf(fragment) >= 0) return true;
        }
        return false;
    }

    function classList(el) {
        var cn = el.className;
        if (cn && cn.baseVal !== undefined) cn = cn.baseVal;
        return typeof cn === "string" ? cn.split(/\s+/) : [];
    }

    // ---------------------------------------------------------------- which display
    //
    // Ask the instrument element, never the page markup (DA40G-3). Both views carry some of
    // the other's markup, unused and invisible, so testing for ".eis" or ".mfd-page" reads the
    // PFD as an MFD and loses its CAS, FMA and navigation source.
    A.side = function () {
        return document.querySelector("wtg1000-mfd") ? "MFD" : "PFD";
    };

    // ---------------------------------------------------------------- CAS
    //
    // The CAS window PRE-ALLOCATES its rows: 32 of them on this aircraft, and a cleared
    // message leaves its slot in the DOM with display:none rather than removing it. So a
    // row counts only when it is BOTH visible and non-empty — reading the node list alone
    // would report every message the flight has ever raised.
    //
    // Severity comes from the CLASS LIST and never from colour. The rows carry a "new"
    // class while the message is flashing, which changes the rendered colour underneath
    // it, so a colour test reports the same caution differently depending on when it is
    // sampled.
    A.cas = function () {
        // Every visible copy, not the first copy: see firstVisible above.
        var hosts = document.querySelectorAll(".cas-display");
        var rows = [];
        for (var h = 0; h < hosts.length; h++) {
            if (!visible(hosts[h])) continue;
            var found = hosts[h].querySelectorAll(".annunciation");
            for (var f = 0; f < found.length; f++) rows.push(found[f]);
        }

        var out = [];
        var seen = {};

        for (var i = 0; i < rows.length; i++) {
            var row = rows[i];
            var t = text(row);
            if (!t || !visible(row)) continue;

            var cls = classList(row);
            var severity = "advisory";
            if (cls.indexOf("warning") >= 0) severity = "warning";
            else if (cls.indexOf("caution") >= 0) severity = "caution";
            else if (cls.indexOf("safe-op") >= 0) severity = "status";

            // Two visible copies would otherwise report every caution twice.
            if (seen[t]) continue;
            seen[t] = 1;

            out.push({ text: t, severity: severity, isNew: cls.indexOf("new") >= 0 });
        }

        // ⚠️ The short-text alerts are not in the CAS window (DA40G-28). Every panel.xml <Alert>
        // with a <ShortText> instead of a <Text> - ROLL, PTCH and PTRM (an autopilot servo
        // failed), ←AIL, AIL→, UP ELE and DN ELE (a servo holding force), TRAFFIC, TERRAIN,
        // PULL UP, TAWS NA - is drawn in ONE box beside the altimeter, .warnings-display. They
        // join the CAS list here, so the background CAS watcher announces them exactly as it
        // announces a CAS message.
        //
        // ⚠️ Read them from their conditions, never off the box. The box draws the
        // highest-priority alert ONLY (measured on the NG: TRAFFIC yellow, then PTCH red in its
        // place), so a caution covered by a warning would look cleared, then new again when the
        // warning clears. Each alert is tested here exactly as
        // panel.xml states it (identical on both airframes): the variable, the AFCS circuit
        // (CIRCUIT ON:37) where the alert requires it, and the 6 s hold the servo forces carry.
        //   PFT and AFCS are left out: the pre-flight test and the AFCS self-test are their
        // own announced rows (AFCS_PFT, AFCS_TEST), and saying each twice is noise.
        var shortList = A.shortAlerts();
        for (var q = 0; q < shortList.length; q++) {
            if (seen[shortList[q].text]) continue;
            seen[shortList[q].text] = 1;
            out.push(shortList[q]);
        }

        return out;
    };

    // The most urgent message not acknowledged yet, in the Alerts key's own words ("Warning", "Caution", "Advisory"), "" for
    // none. ⚠️ Read from the CAS window, not the key: only the root menu's key 12 says it. In PFD Opt, XPDR and Map/HSI
    // that key reads "Alerts" whatever waits, and does nothing (PFDOptMenu.ts, XPDRMenu.ts, MapHSIMenu.ts).
    //
    // CAS.tsx draws the new messages in one list and the acknowledged ones in a second. Only a caution or a warning is
    // marked "new", so an advisory is known by its list. The key does not count a safe-op message, so this does not either.
    A.toAcknowledge = function () {
        var hosts = document.querySelectorAll(".cas-display"), level = 0;
        for (var h = 0; h < hosts.length; h++) {
            if (!visible(hosts[h])) continue;
            var box = hosts[h].parentNode, lists = box.querySelectorAll(".cas-display");
            var fresh = lists.length > 1 && lists[0] === hosts[h];
            var rows = hosts[h].querySelectorAll(".annunciation");
            for (var i = 0; i < rows.length; i++) {
                if (!visible(rows[i]) || !text(rows[i])) continue;
                var cls = classList(rows[i]), isNew = cls.indexOf("new") >= 0;
                if (isNew && cls.indexOf("warning") >= 0) level = Math.max(level, 3);
                else if (isNew && cls.indexOf("caution") >= 0) level = Math.max(level, 2);
                else if (fresh && cls.indexOf("advisory") >= 0) level = Math.max(level, 1);
            }
        }
        return ["", "Advisory", "Caution", "Warning"][level];
    };

    /// What the root menu's Alerts key does (RootMenu.ts), from whatever menu is up, which stays up. Nothing is sent with
    /// nothing waiting: the same event opens the Alerts window.
    A.acknowledge = function () {
        try {
            if (!A.toAcknowledge()) return "nothing";
            var instrument = document.querySelector("wtg1000-pfd"), bus = instrument && instrument.g1000ControlPublisher;
            if (!bus || typeof bus.publishEvent !== "function") return "not available";
            bus.publishEvent("pfd_alert_push", true);
            return "ok";
        } catch (e) { return "error " + e; }
    };

    // The panel.xml <ShortText> alerts, from their own conditions (see A.cas). A Timer
    // condition holds for its seconds before the alert shows; the start of each hold is kept
    // on A, so a hold restarts if the agent is reinstalled, as the instrument's own would.
    A._shortSince = {};
    A.shortAlerts = function () {
        var out = [];
        if (typeof SimVar === "undefined") return out;
        function lv(n) { try { return SimVar.GetSimVarValue("L:" + n, "number") || 0; } catch (e) { return 0; } }
        var afcs = false;
        try { afcs = !!SimVar.GetSimVarValue("CIRCUIT ON:37", "bool"); } catch (e) { afcs = false; }
        var now = Date.now();
        function held(key, on, secs) {
            if (!on) { delete A._shortSince[key]; return false; }
            if (A._shortSince[key] === undefined) A._shortSince[key] = now;
            return now - A._shortSince[key] >= secs * 1000;
        }
        function add(on, text, severity) { if (on) out.push({ text: text, severity: severity, isNew: false }); }

        add(lv("TAWS_AVAILABLE") < -1, "TAWS NA", "caution");
        add(lv("TAWS_EDR_PULLUP_ALERT") !== 0, "PULL UP", "warning");
        add(lv("TAWS_EDR_SINK_ALERT") !== 0 ||
            lv("TAWS_NCR_DONTSINK_ALERT_LOSS") !== 0 || lv("TAWS_NCR_DONTSINK_ALERT_SINK") !== 0,
            "TERRAIN", "caution");
        add(lv("COWS_TRAFFIC_WARN") !== 0, "TRAFFIC", "caution");
        add(afcs && lv("AFCS_FAIL_AIL") === 1, "ROLL", "warning");
        add(afcs && lv("AFCS_FAIL_ELE") === 1, "PTCH", "warning");
        add(afcs && lv("AFCS_FAIL_TRIM") === 1, "PTRM", "warning");
        var ail = lv("AFCS_FORCE_AIL"), ele = lv("AFCS_FORCE_ELE");
        // panel.xml spells the arrows "<--AIL" and "AIL-->", and the G1000 draws them as arrows.
        // Never spell them with dashes here: a dash run is a placeholder to the text reader
        // ("AILblank>"), and a screen reader says the arrow characters ("left arrow AIL").
        add(held("ailL", ail === -1, 6) && afcs, "←AIL", "caution");
        add(held("ailR", ail === 1, 6) && afcs, "AIL→", "caution");
        add(held("eleU", ele === 1, 6) && afcs, "UP ELE", "caution");
        add(held("eleD", ele === -1, 6) && afcs, "DN ELE", "caution");
        add(lv("TAWS_TEST") === 1, "TAWS TEST", "status");
        return out;
    };

    // ---------------------------------------------------------------- FMA
    A.fma = function () {
        function one(sel) {
            var e = firstVisible(sel);
            return e ? text(e) : "";
        }
        // The lateral half of the FMA has no CSS class. The vertical modes carry
        // `.fma-ap-vertical-modes`; the lateral mode - GPS, HDG, ROL, LOC, VOR, and whether each
        // is ARMED or CAPTURED - sits in an unclassed sibling (measured live: it read "GPS").
        //
        // Anchored on `.fma-ap-displayed`, which DOES have a class and sits immediately after
        // it - a position relative to a named neighbour, rather than a bare nth-child that
        // would silently pick up the wrong box the moment the layout gains an element.
        function lateral() {
            var anchor = firstVisible(".fma-ap-displayed");
            if (!anchor || !anchor.parentElement) return "";
            var kids = anchor.parentElement.children;
            for (var i = 0; i < kids.length; i++) {
                if (kids[i] === anchor) return i > 0 ? text(kids[i - 1]) : "";
            }
            return "";
        }

        // Each half is an active mode, its armed modes and (vertical) a target, in their own
        // elements; read as one text they weld into "FLC112KTALTS".
        // Lateral: .lateral-active-mode / .lateral-armed-mode. Vertical:
        // .activeVerticalMode, .verticalModeValue + .verticalModeUnits, then the armed modes
        // in `.right`. The target rides last ("target 88 KT") so the CAS watcher can leave it
        // out of its mode comparison: the selected value is spoken by its own announcer.
        function lateralModes() {
            var active = one(".lateral-active-mode");
            if (!active) return lateral();
            var armed = one(".lateral-armed-mode");
            return active + (armed ? ", " + armed + " armed" : "");
        }
        function verticalModes() {
            var host = firstVisible(".fma-ap-vertical-modes");
            if (!host) return "";
            var active = text(host.querySelector(".activeVerticalMode"));
            if (!active) return text(host);
            var parts = [active];
            var rights = host.querySelectorAll(".right");
            for (var i = 0; i < rights.length; i++) {
                var a = text(rights[i]);
                if (a) parts.push(a + " armed");
            }
            var value = text(host.querySelector(".verticalModeValue"));
            var units = text(host.querySelector(".verticalModeUnits"));
            // ⚠️ The sign is an arrow (DA40G-34): VS draws its target unsigned beside an SVG
            // arrow, rotated 180 for down and hidden when there is none.
            var dir = "";
            var arrow = host.querySelector(".verticalModeArrow path");
            if (arrow && classList(arrow).indexOf("hide-element") < 0) {
                dir = /rotate\(\s*180/.test(arrow.getAttribute("transform") || "") ? " down" : " up";
            }
            if (value) {
                target = value + (units ? " " + units : "") + dir;
                parts.push("target " + target);
            }
            return parts.join(", ");
        }

        var target = "";
        return {
            autopilot: one(".fma-ap-label"),
            yawDamper: one(".fma-yd-label"),
            lateral: lateralModes(),
            vertical: verticalModes(),
            target: target
        };
    };

    /// The FMA as the window shows it, a line each, in the Citation's words (C680FmaSpeech.Rows): "Autopilot: AP",
    /// "Lateral: HDG, GPS armed", "Vertical: FLC, ALTS armed" and, when the vertical mode holds a speed, "Speed target: 85 KT".
    /// Any other target stays beside its mode: "Vertical: VS, target 500 FPM down, ALTS armed".
    ///
    /// ⚠️ For the window alone. The CAS watcher speaks the mode changes from the one "Autopilot: " row of A.rows
    /// (G1000CasWatcher), which A.pushMessagesAndModes still makes and which must not change (DA40G-41).
    A.modeRows = function () {
        var f = A.fma(), isSpeed = /^\S+ (KT|KTS|M|MACH)$/i.test(f.target);
        // A slot with nothing active keeps its armed mode: "Lateral: none, GPS armed".
        function slot(active, armed) {
            var bits = [active || "none"];
            for (var i = 0; i < armed.length; i++) {
                var a = armed[i] ? text(armed[i]) : "";
                if (a) bits.push(a + " armed");
            }
            return bits.join(", ");
        }
        var lateral = document.querySelector(".lateral-active-mode")
            ? slot(text(firstVisible(".lateral-active-mode")), [firstVisible(".lateral-armed-mode")]) : f.lateral || "none";

        var host = firstVisible(".fma-ap-vertical-modes"), vert = host && host.querySelector(".activeVerticalMode");
        var vertical = f.vertical || "none";
        if (vert) {
            var mode = text(vert);
            vertical = slot(mode && f.target && !isSpeed ? mode + ", target " + f.target : mode, host.querySelectorAll(".right"));
        }

        // Modes with no "AP" are the flight director's (DA40G-30).
        var on = [f.autopilot, f.yawDamper, !f.autopilot && (f.lateral || f.vertical) ? "FD" : ""].filter(function (x) { return x; });
        var rows = ["Autopilot: " + (on.length ? on.join(", ") : "off"), "Lateral: " + lateral, "Vertical: " + vertical];
        if (isSpeed) rows.push("Speed target: " + f.target);
        return rows;
    };

    // ------------------------------------------------------- navigation source
    A.nav = function () {
        function one(sel) {
            var e = firstVisible(sel);
            return e ? text(e) : "";
        }
        return {
            source: one(".hsi-nav-source") || one(".hsi-map-nav-src"),
            sensitivity: one(".hsi-nav-sensitivity") || one(".hsi-map-nav-sensitivity"),
            suspended: (one(".hsi-nav-susp") || one(".hsi-map-nav-susp")) !== "",
            crossTrack: one(".hsi-gps-xtrack-number"),
            message: one(".hsi-gps-msg")
        };
    };

    // ------------------------------------------------- where the needles are
    //
    // ⚠️ THE NEEDLES ARE NOT TEXT. The course needle and the glideslope diamond are pictures
    // moved by a transform, so a reader of text found only the scale's letter, "Vertical
    // deviation: G", and nothing at all for the localizer (ILS 03 ESOK, 2026-10-30). Read as the
    // display draws them, in the dots of its own scale (published source, msfs-avionics-mirror:
    // CourseNeedleComponent, HSIMapCourseDeviation, VerticalDeviation), and worded as the
    // Citation's PFD window words its pointers.

    /// How far an element is moved along one axis (0 across, 1 down), in pixels; null when it never was.
    A.movedBy = function (e, axis) {
        var m = /translate3d\(\s*(-?[\d.]+(?:e-?\d+)?)px,\s*(-?[\d.]+(?:e-?\d+)?)px/.exec(e.getAttribute("style") || "");
        return m ? parseFloat(m[axis + 1]) : null;
    };

    /// "0.4 dots right", "centred", or "at the right edge" where the display stops the pointer.
    A.pointerAt = function (px, perDot, low, high, less, more, lowEdge, highEdge) {
        if (px === null) return "not available";
        if (px <= low) return "pointer at the " + lowEdge + " edge";
        if (px >= high) return "pointer at the " + highEdge + " edge";
        var dots = Math.round(Math.abs(px) / perDot * 10) / 10;
        return "pointer " + (dots === 0 ? "centred" : dots.toFixed(1) + " dots " + (px > 0 ? more : less));
    };

    /// The course needle, on the rose or on the HSI map, whichever is drawn; "" with neither.
    A.courseRow = function () {
        var source = A.nav().source;
        if (!source) return "";
        var name = /^LOC/.test(source) ? "Localizer: " : "Course: ";
        var none = /^GPS/.test(source) ? "no course" : "no signal";
        var side = function (px, perDot, full) {
            return A.pointerAt(px, perDot, -full, full, "left", "right", "left", "right");
        };

        var map = firstVisible(".hsi-map-container");
        if (map) {
            if (firstVisible(".hsi-map-coursedev-nosignal-text", map)) return name + none;
            var moved = map.querySelector(".hsi-map-deviation");
            if (!moved) return "";
            // The map hides its pointer past the left end and holds it at the right end.
            return name + (visible(moved) ? side(A.movedBy(moved, 0), 35.25, 90) : "pointer at the left edge");
        }

        // NAV 1's, NAV 2's and the GPS's needles are all in the page and one is drawn. Inside it are
        // two groups of the same class: the to/from triangle, then the needle that moves.
        var needles = document.querySelectorAll(".course-needles-rotating > .hsi-rose-needle-group");
        for (var i = 0; i < needles.length; i++) {
            if (!visible(needles[i])) continue;
            var parts = needles[i].querySelectorAll(".hsi-rose-needle-group");
            if (parts.length < 2) return "";
            var needle = parts[parts.length - 1];
            if (!visible(needle)) return name + none;
            var from = /180deg/.test(parts[0].getAttribute("style") || "");
            return name + side(A.movedBy(needle, 0), 32, 79.5) + (/^VOR/.test(source) ? (from ? ", from" : ", to") : "");
        }
        return "";
    };

    /// The glideslope, glidepath and VNAV pointers beside the altitude tape, one row each.
    A.verticalRows = function () {
        var box = firstVisible(".verticaldev-box");
        if (!box) return [];
        var words = A.fieldsOf(box);
        // "G, NO, GS" is the scale's letter and the flag saying there is no signal behind it.
        if (/NO,?\s*GS/i.test(words)) return ["Vertical deviation: no glideslope signal"];
        if (/NO,?\s*GP/i.test(words)) return ["Vertical deviation: no glidepath signal"];

        var rows = [];
        function row(name, e) {
            if (e && visible(e)) rows.push(name + ": " + A.pointerAt(A.movedBy(e, 1), 40, -99.5, 104.5, "above", "below", "top", "bottom"));
        }
        // Two diamonds in the page's order: the live one, then the grey preview of a glidepath to come.
        var diamonds = box.querySelectorAll(".vertdev-diamond-deviation");
        row(/^GPS/.test(A.nav().source) ? "Glidepath" : "Glideslope", diamonds[0]);
        row("Glidepath preview", diamonds[1]);
        row("Vertical path", box.querySelector(".vertdev-vnav-deviation"));
        return rows;
    };

    // ------------------------------------------------- the PFD's optional windows
    //
    // The wind, the bearing pointers and the other windows the pilot turns on from PFD Opt are
    // OFF by default, so a scrape taken at rest finds nothing there.
    //
    // Every one is reported only while VISIBLE, as the popout panes are: the markup is
    // permanent and the visibility is not.
    /// The wind box. "NO WIND DATA" is the G1000's own text, and it is correct until the air
    /// data has a valid wind, which on the ground it does not.
    ///
    /// ⚠️ The overlay holds several alternative LAYOUTS at once - opt1, opt2 - and the
    /// unused ones are classed hide-element. Their CHILDREN still pass an offsetParent
    /// visibility test, because hide-element does not use display:none, so reading the
    /// overlay's textContent yields "NO WIND DATA000360°0KT": the live text with two dead
    /// layouts welded onto it. Skip any child carrying hide-element, and check that class
    /// rather than trusting the visibility of what is inside it.
    A.wind = function () {
        var w = firstVisible(".wind-overlay");
        if (!w) return "";

        var parts = [];
        for (var i = 0; i < w.children.length; i++) {
            var c = w.children[i];
            if (isMarkedHidden(c)) continue;
            if (!visible(c)) continue;

            var t = text(c);
            if (t && parts.indexOf(t) < 0) parts.push(t);
        }

        return parts.join(" ");
    };

    // Which facility the tuned COM belongs to — "VCBI GROUND" beside the frequency. The G1000
    // names the station for the active COM in its own box on the PFD.
    //
    // The box exists on the PFD only (measured: one .com-info-box there, none on the MFD),
    // so this contributes nothing on the MFD rather than needing a side test.
    A.pushComStation = function (rows) {
        var box = firstVisible(".com-info-box");
        if (!box) return;
        var name = text(box);
        if (name) rows.push("COM station: " + name);
    };

    /// Every radio drawn, as fields: {kind, n, active, ident, standby, tuning, transmit, failed}.
    ///
    /// Which radio the tuning knob will act on, and which COM would actually TRANSMIT, are
    /// display state: the aeroplane marks them with a `select` class on the frequency
    /// container and a `transmit-selected` on the active frequency.
    ///
    /// Structure, read from the live PFD: `.navcom-frequencies left` holds the two NAV
    /// rows and `right` the two COM rows; each row is a
    /// `.navcom-frequencyelement-container` carrying `select` when the knob is on it, with
    /// `.navcom-freqstandby` and `.navcom-freqactive` inside.
    A.radioList = function () {
        var out = [];

        var sides = [[".navcom-frequencies.left", "NAV"], [".navcom-frequencies.right", "COM"]];

        for (var s = 0; s < sides.length; s++) {
            var box = firstVisible(sides[s][0]);
            if (!box) continue;

            var rows = box.querySelectorAll(".navcom-frequencyelement-container");
            var n = 0;

            for (var i = 0; i < rows.length; i++) {
                if (!visible(rows[i])) continue;
                n++;

                var active = rows[i].querySelector(".navcom-freqactive");
                var standby = rows[i].querySelector(".navcom-freqstandby");
                if (!active && !standby) continue;

                var radio = { kind: sides[s][1], n: n, active: active ? text(active) : null,
                              standby: standby ? text(standby) : null };

                // The knob acts on exactly one radio per side, and turning it while the
                // box is on the other one retunes a radio the pilot did not mean to.
                radio.tuning = hasClassContaining(rows[i], "select");

                // Which COM the transmit key would key. There is no SimVar for it.
                radio.transmit = !!(active && hasClassContaining(active, "transmit-selected"));

                // A failed radio: the knob then does nothing. Measured live on this airframe:
                // NAV 2 and COM 2 carry "failed-instr" while NAV 1 and COM 1 do not, and the
                // class does NOT follow the tuning cursor - pushing the cursor from COM 2 to
                // COM 1 left the class on COM 2 and did not put it on COM 1. So it is a real
                // state, not selection styling.
                //
                // Nothing is ANNOUNCED for it - the owner's ruling is that a state the display
                // can report is scanned for - so the row has to carry it.
                radio.failed = hasClassContaining(rows[i], "failed-instr");

                // The station a NAV radio receives, as drawn beside its active frequency: "ISPT". The G1000 empties or
                // hides it with no signal, and a COM radio has none (NavComFrequencyElement in the source).
                var ident = rows[i].querySelector(".navcom-ident");
                radio.ident = ident && visible(ident) && !radio.failed ? text(ident) : "";

                out.push(radio);
            }
        }

        return out;
    };

    A.radios = function () {
        return A.radioList().map(function (r) {
            var bits = [r.kind + " " + r.n];
            // With the ident, so that a station coming in counts as a changed row and the window reads itself again.
            if (r.active !== null) bits.push("active " + r.active + (r.ident ? " " + r.ident : ""));
            if (r.standby !== null) bits.push("standby " + r.standby);
            if (r.tuning) bits.push("TUNING");
            if (r.transmit) bits.push("TRANSMIT");
            if (r.failed) bits.push("FAILED");
            return bits.join(", ");
        });
    };

    /// The V-speed bugs that are switched on, the fastest first: ["Vne 172", "Vy 90"]. Which are on is a choice the pilot
    /// made on the Timer and References window, and nothing else reports it.
    ///
    /// ⚠️ The values come from the PFD's own V-speed settings, never off the tape. A bug on the moving tape draws its letter
    /// alone; its number is only drawn while the airspeed is below the tape. The setting names and the order of
    /// precedence (the pilot's value, the FMS's, the aircraft's) are the published source's (VSpeedUserSettingUtils.activeValue).
    A.speedBugs = function () {
        return A.vSpeeds().filter(function (v) { return v.shown; })
            .sort(function (a, b) { return b.knots - a.knots; }).map(function (v) { return v.label + " " + v.knots; });
    };

    /// Every V-speed the PFD has a value for, whether its bug is on or not: [{ name, label, knots, shown }].
    A.vSpeeds = function () {
        var found = [];
        try {
            var pfd = document.querySelector("wtg1000-pfd"), store = pfd && pfd.vSpeedSettingManager;
            if (!store) return found;
            var setting = function (kind, name) {
                var s = store.tryGetSetting("vSpeed" + kind + "_" + name);
                return s ? s.get() : undefined;
            };
            // The tape can leave out a V-speed the aircraft has: its own list of bugs says which it draws.
            var drawn = null;
            try { drawn = pfd.airframeOptions.airspeedIndicatorConfig.vSpeedBugConfigs.map(function (b) { return b.name; }); }
            catch (e) { drawn = null; }
            store.vSpeedGroups.forEach(function (group) {
                group.vSpeedDefinitions.forEach(function (def) {
                    var user = setting("UserValue", def.name), fms = setting("FmsValue", def.name);
                    var knots = user >= 0 ? user : fms > 0 ? fms : setting("DefaultValue", def.name);
                    if (!(knots > 0)) return;
                    // "VNE" is one word to a screen reader's ear as "Vne", like the others.
                    var label = String(def.label || def.name);
                    if (/^V[A-Z0-9]{1,4}$/i.test(label)) label = "V" + label.slice(1).toLowerCase();
                    found.push({ name: String(def.name), label: label, knots: Math.round(knots),
                        shown: !(drawn && drawn.indexOf(def.name) < 0) && setting("Show", def.name) === true });
                });
            });
        } catch (e2) { return []; }
        return found;
    };

    /// The airspeed tape as the PFD draws it: { ok, failed, ias, minimum, maximum, trend, lookahead, bands, speeds }, or
    /// { ok: false } when there is no tape to read or the display is dark. The numbers are the tape's own data source and
    /// its own colour bands (garminsdk AirspeedTape), never measured off the drawing: it slides, and cuts a band off at its edge.
    A.speedTape = function () {
        var pfd = document.querySelector("wtg1000-pfd"), data = pfd && pfd.airspeedIndicatorDataProvider;
        var config = pfd && pfd.airframeOptions && pfd.airframeOptions.airspeedIndicatorConfig;
        if (!data || !config || !config.colorRangeDefinitions || !A.powered()) return { ok: false };
        if (data.isDataFailed.get()) return { ok: true, failed: true };
        // A band's end is a number, or a function that gives one, plain or as something to read.
        function end(def) {
            var v = typeof def === "function" ? def().value : def;
            return v && typeof v.get === "function" ? v.get() : v;
        }
        var bands = [];
        config.colorRangeDefinitions.forEach(function (d) {
            var from = Math.round(end(d.minimum)), to = Math.round(end(d.maximum));
            if (to > from) bands.push({ color: String(d.color), from: from, to: to });
        });
        // The arrow's own visibility: the tape hides it for a small change, and off the scale.
        var arrow = document.querySelector(".airspeed-trend"), ias = data.iasKnots.get(), scale = config.tapeScaleOptions || {};
        return {
            ok: true, failed: false, ias: ias, minimum: scale.minimum, maximum: scale.maximum,
            trend: arrow && arrow.style.display !== "none" ? Math.round(ias + data.iasTrend.get()) : null,
            lookahead: data.trendLookahead.get(), bands: bands, speeds: A.vSpeeds()
        };
    };

    /// For the speed keys (G1000SpeedTape.Parse).
    A.speedTapeJson = function () {
        try { return JSON.stringify(A.speedTape()); }
        catch (e) { return JSON.stringify({ ok: false, error: String(e) }); }
    };

    /// The tape as lines: the airspeed with the colours beside it, where the trend arrow ends, the bands from the bottom up.
    A.speedTapeRows = function () {
        var t;
        try { t = A.speedTape(); } catch (e) { return []; }
        if (!t.ok) return [];
        if (t.failed) return ["Airspeed: FAILED"];
        var WORDS = { BarberPole: "red and white stripes" };
        function word(b) { return WORDS[b.color] || b.color.toLowerCase(); }
        // The colour goes by the speed said: 59.97 is "60" and white.
        var rows = [], beside = [], merged = [], ias = Math.round(t.ias);
        // The green band is two pieces, half as wide beside the white: one band to say.
        t.bands.forEach(function (b) {
            if (b.from <= ias && ias < b.to) beside.push(word(b));
            var below = merged.filter(function (m) { return m.color === b.color && m.to === b.from; })[0];
            if (below) below.to = b.to;
            else merged.push({ color: b.color, from: b.from, to: b.to });
        });
        // Under the bottom of the scale the PFD shows dashes.
        rows.push("Airspeed: " + (t.ias < t.minimum ? "below " + t.minimum
            : ias + (beside.length ? ", " + beside.join(" and ") : "")));
        // Braking hard, the arrow runs off the bottom of the scale and its end works out below zero.
        if (t.trend !== null) rows.push("Speed trend: " + (t.trend < t.minimum ? "below " + t.minimum : t.trend) + " in " + t.lookahead + " seconds");
        if (merged.length) rows.push("Speed bands: " + merged.map(function (b) {
            return word(b) + (b.from <= t.minimum ? " below " + b.to : b.to >= t.maximum ? " above " + b.from : " " + b.from + " to " + b.to);
        }).join(", "));
        return rows;
    };

    A.pfdWindows = function () {
        var out = [];

        function shown(sel) {
            var e = document.querySelector(sel);
            return e && visible(e) ? e : null;
        }

        // The selected values are what the pilot has ASKED FOR rather than what the aeroplane
        // is doing. Altitude is always on the screen; heading and course sit in their own
        // boxes; the selected vertical speed appears only in VS mode.
        // The radios are pushed by the main row list, for both displays: never push them here
        // too, or the PFD reads every frequency twice.

        var wind = A.wind();
        if (wind) out.push("Wind: " + wind);

        out = out.concat(A.speedTapeRows());
        var bugs = A.speedBugs();
        if (bugs.length) out.push("Speed bugs: " + bugs.join(", "));

        var pre = shown(".preselect-box");
        if (pre) {
            var alt = spacedText(pre);
            if (alt) out.push("Selected altitude: " + alt + " feet");
        }

        // The boxes carry their own abbreviation ("HDG 006"), so the label is stripped
        // rather than lower-cased - "Selected hdg 006" reads as a typo, not a heading.
        //
        // ⚠️ The word comes from the abbreviation on screen, never a fixed one: the lower box
        // swaps between CRS and DTK, which are different quantities. CRS is the course the
        // PILOT selects for VOR/LOC or OBS, DTK is the DESIRED TRACK the GPS computes from the
        // active leg, which no knob sets. Which one is showing also says whether the HSI is in
        // OBS mode, and that is not recoverable from the number.
        var ABBREV = { HDG: "heading", CRS: "course", DTK: "desired track" };
        function selected(sel, label) {
            var e = shown(sel);
            if (!e) return;
            var raw = spacedText(e).trim();
            var m = /^(HDG|CRS|DTK)\s*/i.exec(raw);
            var v = raw.replace(/^(HDG|CRS|DTK)\s*/i, "").trim();
            // A "Selected" value the pilot did NOT select would be a lie, so DTK drops the
            // word rather than borrowing it.
            var word = m ? ABBREV[m[1].toUpperCase()] : label;
            if (!v) return;
            out.push((word === "desired track" ? "Desired track: " : "Selected " + word + ": ") + v);
        }
        selected(".hdg-box", "heading");
        selected(".dtk-box", "course");

        var svs = shown(".vsi-selected-vs");
        if (svs) {
            var vs = spacedText(svs);
            if (vs) out.push("Selected vertical speed: " + vs + " feet per minute");
        }

        // Bearing and distance to the active fix.
        var brg = shown(".FixBrgValue");
        var dis = shown(".FixDistValue");
        if (brg || dis) {
            var bits = [];

            // ⚠️ The active leg is "FROM -> TO", two fields in #CenterBarTopLeft. The first
            // ident-shaped .dataField on the page is the FROM fix; the TO fix, where the
            // aeroplane is going, is the last field of that box. The FROM fix is said too,
            // because "2700FT to WG607" is how the leg reads on screen.
            var legBox = document.getElementById("CenterBarTopLeft");
            var legFields = legBox ? legBox.querySelectorAll(".dataField") : [];
            var legIds = [];
            for (var lf = 0; lf < legFields.length; lf++) {
                var lt = text(legFields[lf]);
                if (lt) legIds.push(lt);
            }
            if (legIds.length >= 2) bits.push(legIds[legIds.length - 1] + ", from " + legIds[0]);
            else if (legIds.length === 1) bits.push(legIds[0]);

            if (brg) bits.push("bearing " + spacedText(brg));
            if (dis) bits.push("distance " + spacedText(dis));
            out.push("Active waypoint: " + bits.join(", "));
        }

        // The waypoint alerter - "Next DTK 275° in 5 sec", flashing in the same box as the
        // turn comes up. It is the G1000's turn anticipation, the one cue before the leg changes.
        var alerter = shown(".waypoint-alerter");
        if (alerter) {
            var at = spacedText(alerter);
            if (at) out.push("Waypoint alert: " + at);
        }

        out = out.concat(A.verticalRows());

        // The information bar along the bottom: outside air temperature, ISA deviation, true
        // airspeed, ground speed. Some of these have SimVars MSFSBA answers elsewhere, and
        // they are read here anyway: the point of a display window is to say what the
        // DISPLAY says.
        var info = [];
        var bar = [[".bip-oat", ""], [".bip-isa", ""], [".airspeed-tas-display", ""],
                   [".bip-gs", ""]];
        for (var b = 0; b < bar.length; b++) {
            var e = shown(bar[b][0]);
            if (!e) continue;
            var v = A.fieldsOf(e).replace(/,\s*/g, " ").trim();
            if (v) info.push(v);
        }
        if (info.length) out.push("Information bar: " + info.join(", "));

        // The timer and the clock share a box and both matter: the timer is what a pilot
        // starts on a hold or an approach, the clock is UTC for a position report.
        var clock = shown(".bip-time");
        if (clock) {
            // The box labels its clock "UTC" and the value carries the suffix too, so the
            // fields join into "UTC 06:24:02 UTC". One is a label and one is a unit; the
            // pilot needs to hear it once.
            var ct = A.fieldsOf(clock).replace(/,\s*/g, " ").trim()
                      .replace(/\s+UTC$/, "").replace(/\s+/g, " ").trim();
            if (ct) out.push("Time: " + ct);
        }

        // THE ALTIMETER SETTING, and whether it is on STANDARD. "STD BARO" means 29.92 is
        // set, which above the transition altitude is correct and below it is an error
        // worth hearing about - and it is a MODE, not a number, so no barometric readout
        // elsewhere in MSFSBA reports it.
        var press = shown(".pressure-box");
        if (press) {
            var pv = spacedText(press);
            if (pv) out.push("Altimeter setting: " + pv);
        }

        // The transponder in words: code, mode and whether it is identing. The display
        // abbreviates - "XPDR 1000 STBY". The code is spelt out so a screen reader reads four
        // digits rather than "one thousand".
        // 2024's WTG1000v2 names the box .xpdr-content; the 2020 G1000 NXi .xpdr-container.
        var xpdr = shown(".xpdr-content") || shown(".xpdr-container");
        if (xpdr) {
            var parts = A.fieldsOf(xpdr).split(", ");
            var bits = [];
            for (var x = 0; x < parts.length; x++) {
                var v = parts[x];
                if (/^XPDR$/i.test(v)) continue;
                if (/^\d{4}$/.test(v)) { bits.push("code " + v.split("").join(" ")); continue; }
                if (/^STBY$/i.test(v)) { bits.push("standby"); continue; }
                if (/^ALT$/i.test(v)) { bits.push("altitude reporting"); continue; }
                if (/^GND$/i.test(v)) { bits.push("ground"); continue; }
                if (/^ON$/i.test(v)) { bits.push("on"); continue; }
                bits.push(v);
            }
            if (bits.length) out.push("Transponder: " + bits.join(", "));
        }

        // Bearing pointers 1 and 2. Each carries the navaid it is pointing at, the
        // bearing to it and the distance - and an unset field renders as underscores,
        // which spacedText already turns into "blank".
        var sides = [["left", "1"], ["right", "2"]];
        for (var i = 0; i < sides.length; i++) {
            var host = shown("." + sides[i][0] + "-brg-ptr-container");
            if (!host) continue;
            var ident = spacedText(host.querySelector("." + sides[i][0] + "-brg-ptr-ident"));
            var crs = spacedText(host.querySelector("." + sides[i][0] + "-brg-ptr-crs"));
            var dist = spacedText(host.querySelector("." + sides[i][0] + "-brg-ptr-dist"));
            var bits = [];
            if (ident) bits.push(ident);
            if (crs) bits.push(crs);
            if (dist) bits.push(dist);
            if (bits.length) out.push("Bearing pointer " + sides[i][1] + ": " + bits.join(", "));
        }

        // Field-wise, not as text: the box is separate elements, and joined as text the source
        // runs into the frequency ("DME NAV1110.50 blank NM").
        var dme = shown(".DME-window");
        if (dme) out.push("DME: " + A.fieldsOf(dme));

        // The wind is read once, at the top, by A.wind(): never read .wind-overlay again here.
        // The three wind modes look identical without a wind solution because each mode's
        // block stays hidden and the overlay shows its own NO WIND DATA placeholder, which
        // A.wind() reads as the display prints it, with no explanation added (DA40-8).

        // Approach minimums, shown against the altitude tape once the pilot has set one.
        var mins = shown(".mins-temp-comp-container");
        if (mins) out.push("Minimums: " + spacedText(mins));

        return out;
    };

    // ---------------------------------------------------------------- softkeys
    //
    // The bezel's twelve softkeys, in order, with the label the display is CURRENTLY
    // showing — they change per page, so they have to be read live rather than laid out
    // as a fixed list. A blank slot is a real state and is reported as such: the pilot
    // needs to know a key does nothing here, not that it is missing.
    A.softkeys = function () {
        var host = firstVisible(".softkeys-container");
        if (!host) return [];

        var tabs = host.querySelectorAll(".softkey-tab");
        var out = [];

        for (var i = 0; i < tabs.length; i++) {
            var tab = tabs[i];
            var label = text(tab.querySelector(".softkey-tab-label"));
            var value = text(tab.querySelector(".softkey-tab-value"));
            var cls = classList(tab);
            // The key's light: a bar under the label, drawn (`shown`) only on a key that is on or
            // off, and green (`indicating`, `indicating-dim` on a disabled key) when it is on
            // (SoftKey.tsx). A picture, so no text says it. Null on a key with no light.
            var light = tab.querySelector(".softkey-tab-indicator"), bar = light ? classList(light) : [];

            out.push({
                index: i + 1,
                label: label,
                value: value,
                lit: bar.indexOf("shown") < 0 ? null
                    : bar.indexOf("indicating") >= 0 || bar.indexOf("indicating-dim") >= 0,
                // The whole key glows: only Alerts does, while it has messages (RootMenu.ts).
                active: cls.indexOf("highlighted") >= 0,
                // The G1000 disables a softkey it cannot honour on the current page and marks
                // it `text-disabled` (grey, rgb(70,70,70)) — 22 labelled keys across 8 pages,
                // measured live. Without this the pilot hears "Softkey 5: Activate", presses
                // it, and gets silence with nothing to say why. On the Flight Plan Catalog,
                // where a SimBrief plan is activated, NINE of the twelve keys are dimmed until
                // a flight is focused.
                disabled: cls.indexOf("text-disabled") >= 0
            });
        }

        return out;
    };

    // ------------------------------------------------------------ popout panes
    //
    // Several softkeys do not change the softkey row at all - they open a DIALOG over the
    // display. Tmr/Ref and Nearest are two of them on the PFD.
    //
    // A dialog is open when its OPACITY is not zero, and by nothing else. All four of the
    // PFD's dialogs are permanently display:block, visibility:visible, 310 by 220, and
    // carrying the class "quickclosed" whether open or shut - measured. A closed one is
    // simply transparent. Filtering on display, visibility, size or that class name finds
    // four windows that are not on screen; filtering on opacity finds the one that is.
    //
    // The four are Nearest Airports, Alerts (the full text behind the CAS abbreviations),
    // Timer and References, and ADF/DME Tuning.
    /// Every message in the PFD Alerts window's list, whether or not the window is open.
    A.alertMessages = function () {
        var out = [];
        var items = document.querySelectorAll(".alerts-container .alerts-message");
        for (var i = 0; i < items.length; i++) {
            if (window.getComputedStyle(items[i]).display === "none") continue;
            var t = spacedText(items[i]);
            // An empty slot draws only its " - " separator, as while the G1000 reboots mid-start.
            if (!/[A-Za-z0-9]/.test(t)) continue;
            if (t && out.indexOf(t) < 0) out.push(t);
        }
        return out;
    };

    /// <paramref name="only"/>, when given, is the one dialog to read.
    A.panes = function (only) {
        var out = [];
        var dialogs = only ? [only] : document.querySelectorAll(".popout-dialog");

        for (var i = 0; i < dialogs.length; i++) {
            var d = dialogs[i];
            var cls = classList(d).join(" ");
            if (!visible(d)) continue;
            if (parseFloat(window.getComputedStyle(d).opacity || "1") < 0.05) continue;

            var title = text(d.querySelector(".popout-dialog-title")) ||
                        (/nearest-airport/.test(cls) ? "Nearest Airports" : "");
            var lines = A.procChoiceLines(d);

            // The page selector. What the FMS knob opens: the six page GROUPS across the
            // bottom and the PAGES of whichever group is current. Read as its own shape
            // because run together it is the useless "MapWPTAuxFPLNRSTEIS". The selector
            // closes itself a second or so after the last turn, so what it says is transient.
            // ⚠️ A structured read must win outright, not merely go first: the generic arm
            // below pushes into the SAME array, so a dialog procChoiceLines has read would be
            // read a second time as one welded run.
            if (lines.length) {
                // Already read properly by procChoiceLines - leave it alone.
            } else if (/mfd-pageselect/.test(cls)) {
                var tabs = d.querySelectorAll(".mfd-pageselect-tabs > *");
                var groups = [];
                for (var g = 0; g < tabs.length; g++) {
                    var gt = text(tabs[g]);
                    if (!gt) continue;
                    groups.push(gt + (classList(tabs[g]).indexOf("active-tab") >= 0 ? " (current)" : ""));
                }
                if (groups.length) lines.push("Groups: " + groups.join(", "));

                var pgs = d.querySelectorAll(".mfd-pageselect-group .popout-menu-item");
                for (var q = 0; q < pgs.length; q++) {
                    var pt = text(pgs[q]);
                    if (!pt) continue;
                    var cur = classList(pgs[q]).indexOf("highlight-select") >= 0 ||
                              !!pgs[q].querySelector(".highlight-select");
                    lines.push("  " + pt + (cur ? " (current)" : ""));
                }
                out.push({ title: "Page selector", lines: lines });
                continue;
            }

            // THE PAGE MENU. The MENU key's options for whatever page is up. An entry the
            // page cannot offer right now is CLASSED disabled rather than removed, and
            // saying so is the point: a pilot who cannot see it greyed out would otherwise
            // select it and get silence.
            if (/mfd-pagemenu/.test(cls)) {
                var items = d.querySelectorAll(".popout-menu-item");
                for (var m = 0; m < items.length; m++) {
                    var mt = text(items[m]);
                    if (!mt) continue;
                    var mc = classList(items[m]);
                    var selected = mc.indexOf("highlight-select") >= 0 ||
                                   !!items[m].querySelector(".highlight-select");
                    lines.push(mt
                        + (mc.indexOf("text-disabled") >= 0 ? ", dimmed" : "")
                        + (selected ? ", selected" : ""));
                }
                var back = text(d.querySelector(".mfd-pagemenu-backmessage"));
                if (back) lines.push(back);
                out.push({ title: "Page menu", lines: lines });
                continue;
            }

            // The nearest-airport list has NAMED fields, so it is read as fields rather
            // than as its own textContent - which runs together into "VCBI0200.4 NMILS".
            var items = d.querySelectorAll(".nearest-airport-item");
            // ⚠️ Guarded again here, because this method has three separate if-chains:
            // whatever reads a dialog properly must stop every later arm, not just the next.
            if (lines.length) {
                // Already read properly above - leave it alone.
            } else if (items.length) {
                for (var k = 0; k < items.length; k++) {
                    var it = items[k];

                    // The list PRE-ALLOCATES its rows exactly like the CAS window does -
                    // an unused slot renders as "____, 359, __._ NM, VFR, _____ FT", which
                    // is four empty aerodromes read out after the real ones. A row counts
                    // only when its identifier is a real one.
                    var ident = text(it.querySelector(".nearest-airport-name"));
                    if (!ident || /^_+$/.test(ident)) continue;

                    var parts = [
                        text(it.querySelector(".nearest-airport-name")),
                        text(it.querySelector(".nearest-airport-bearing")),
                        text(it.querySelector(".nearest-airport-distance")),
                        text(it.querySelector(".nearest-airport-approach")),
                        text(it.querySelector(".nearest-airport-freqtype")),
                        text(it.querySelector(".nearest-airport-frequency")),
                        text(it.querySelector(".nearest-airport-rwy-number"))
                    ].filter(function (x) { return x; });
                    if (parts.length) lines.push(parts.join(", "));
                }
            } else if (A.groupboxLines(d).length) {
                lines = A.groupboxLines(d);
            } else if (d.querySelector(".ui-control-list-content")) {
                // A list is one line per item, the knob's one marked. The PFD Alerts window
                // holds its messages in a ui-control-list, whose container the row walk below
                // would read as ONE line.
                var lc = d.querySelector(".ui-control-list-content");
                for (var li = 0; li < lc.children.length; li++) {
                    var item = lc.children[li];
                    if (!visible(item)) continue;
                    var lt2 = spacedText(item);
                    if (!lt2) continue;
                    var picked = classList(item).indexOf("highlight-select") >= 0 ||
                                 !!item.querySelector(".highlight-select");
                    lines.push(lt2 + (picked ? ", selected" : ""));
                }
            } else {
                // One line per row of the pane, so a reader can arrow through it, with
                // the text nodes spaced rather than run together.
                var kids = d.children.length === 1 ? d.children[0].children : d.children;
                for (var c = 0; c < kids.length; c++) {
                    var line = spacedText(kids[c]);
                    if (line) lines.push(line);
                }
                if (!lines.length) {
                    var whole = spacedText(d);
                    if (whole) lines.push(whole);
                }
            }

            // No dialog carries a title element, so the pane names itself with its own
            // first line - "Timer", "Alerts", "ADF/DME TUNING" - which is what a sighted
            // pilot reads at the top of it anyway.
            //
            // A dialog built from GROUPBOXES needs its heading found separately: the
            // header is a plain child that the groupbox walk skips, so shifting the first
            // line instead would steal a group heading and orphan its fields (Direct-To).
            if (!title) {
                for (var h = 0; h < d.children.length; h++) {
                    // FRAGMENT, not a token: the children are "groupbox-container" and
                    // "groupbox mfd-system-setup-group", and an exact-token test skips
                    // only the second - so a groupbox's own text could be stolen as the
                    // dialog title.
                    if (hasClassContaining(d.children[h], "groupbox")) continue;
                    var ht = text(d.children[h]);
                    if (ht && ht.length <= 40) { title = ht; break; }
                }
            }
            if (!title && lines.length && lines[0].charAt(lines[0].length - 1) !== ":") {
                title = lines.shift();
            }

            // The heading is the title, so it is not also a line. A pane whose title came from
            // its own header child still has that header in its lines, because the row walk
            // above reads every child; it is removed here, compared on letters and digits only.
            var titleKey = String(title || "").toUpperCase().replace(/[^A-Z0-9]/g, "");
            if (titleKey) {
                lines = lines.filter(function (l) {
                    return String(l).toUpperCase().replace(/[^A-Z0-9]/g, "") !== titleKey;
                });
            }
            if (lines.length || title) out.push({ title: title || "Window", lines: lines });
        }

        return out;
    };

    // =========================================================== the MFD
    //
    // Everything below belongs to the multi-function display. It is a different SHAPE of
    // screen from the PFD: a permanent engine strip down the left, a NAV/COM box and a
    // navigation data bar across the top, and one PAGE in the middle that the FMS knob
    // steps through. The softkey row is shared and is read by the same A.softkeys().

    // ------------------------------------------------------------ power-up screen
    //
    // The MFD comes up on a confirmation screen carrying the NAVIGATION DATA CYCLE and
    // its expiry, and nothing else on the aeroplane says when the database runs out.
    // Until it is acknowledged the MFD shows no pages at all and every other selector below is
    // empty: without this the window would read as broken rather than as waiting.
    A.startup = function () {
        var sc = document.querySelector(".startup-confirm-screen");
        if (!sc || !visible(sc)) return null;
        return spacedText(sc);
    };

    // ------------------------------------------------------------- NAV/COM box
    //
    // Two radios per side, each rendering ACTIVE and STANDBY in one container whose
    // textContent runs them together with the tuning scroller between them
    // ("110.30100.12110.50"). The frequencies themselves are stock SimVars MSFSBA already
    // reads on the Radios panel, so what is taken here is what the DISPLAY alone knows:
    // which radio the tuning cursor is on, and which one is transmitting.
    A.navcom = function () {
        function oneSide(rootSel, kind) {
            // ⚠️ firstVisible, never document.querySelector: the MFD carries a NavComBox it
            // never shows, and a bare querySelector would report a tuning state for radios
            // that are not on that screen at all.
            var root = firstVisible(rootSel);
            if (!root) return null;
            var containers = root.querySelectorAll(".navcom-frequencyelement-container");
            var selected = 0;
            for (var i = 0; i < containers.length; i++) {
                if (classList(containers[i]).indexOf("selected") >= 0) selected = i + 1;
            }
            var border = root.querySelector(".radio-armed-border");
            var state = "";
            if (border) {
                var bc = classList(border);
                if (bc.indexOf("standby") >= 0) state = "standby";
                else if (bc.indexOf("inactive") >= 0) state = "inactive";
                else if (bc.indexOf("active") >= 0) state = "transmitting";
            }
            return { kind: kind, selected: selected, state: state };
        }
        var sides = [oneSide("#NavComBox #Left", "NAV"), oneSide("#NavComBox #Right", "COM")];
        var out = [];
        for (var i = 0; i < sides.length; i++) if (sides[i]) out.push(sides[i]);
        return out;
    };

    // ------------------------------------------------------- navigation data bar
    //
    // Four PILOT-CONFIGURABLE slots (GS, DTK, TRK and ETE by default, changed on the AUX
    // system-setup page), so they are read as whatever they currently are rather than
    // against a fixed list - a fixed list would silently report the wrong label for a
    // pilot who reconfigured them.
    A.navDataBar = function () {
        var out = [];
        var slots = document.querySelectorAll(".nav-data-bar-field-slot");
        for (var i = 0; i < slots.length; i++) {
            var t = spacedText(slots[i]);
            if (t) out.push(t);
        }
        return out;
    };

    // The page's name, as the INSTRUMENT gives it; the title drawn in the data bar only adds
    // detail (see `stale` below).
    //
    // ⚠️ The drawn title cannot be trusted alone. Some pages leave it blank (every NRST page
    // does, DA40G-11), and elsewhere it lags behind the page: measured across all 17 real MFD
    // pages, nine named another page while the pageKey was correct every time. VOR, NDB and
    // Intersection Information drew "WPT - Airport Information"; Nearest Intersections, NDB
    // and VOR drew "NRST - Nearest Airports".
    //
    // Where the instrument has no page name, the drawn title is used, and then the page
    // selector, which works while CLOSED: it keeps its active tab and highlighted entry in
    // the DOM long after it has faded out. The PFD always takes that way: its openPageKey is
    // permanently empty (it has windows, not pages), so pageName() is empty there.


    A.pageTitle = function () {
        var shown = text(firstVisible(".nav-data-bar-page-title"));

        var model = A.M.pageName();
        if (model && model.page) {
            // The drawn title's own page half, after the group prefix if it has one. Both a
            // hyphen and an en dash appear in the live markup.
            var drawnPage = shown ? String(shown).split(/\s+[-–—]\s+/).pop().trim() : "";
            var norm = function (t) { return String(t).toUpperCase().replace(/[^A-Z0-9]/g, ""); };

            // ⚠️ A drawn title that names another page is stale; one that names no page is a
            // sub-view, and wins. On VorInformation the bar still says "Airport Information",
            // which IS a page in the map and is simply the one we left; on AirportInformation
            // it says "Airport Chart", which is NO page in the map because it is the Charts tab
            // of this one, and the pilot is genuinely looking at a chart. Testing whether the
            // drawn name EXTENDS the model's would lose the chart.
            var stale = false;
            if (drawnPage && norm(drawnPage) !== norm(model.page)) {
                try {
                    var map = A.M.pageMap() || [];
                    for (var g = 0; g < map.length && !stale; g++) {
                        var ps = map[g].pages || [];
                        for (var p = 0; p < ps.length; p++) {
                            if (ps[p].key && norm(ps[p].name) === norm(drawnPage)) { stale = true; break; }
                        }
                    }
                } catch (e) { stale = true; }   // cannot check - trust the instrument
            }

            // The GROUP always comes from the model, so the name a pilot hears back is the
            // name they picked in the page box.
            return model.group + " - " + ((drawnPage && !stale) ? drawnPage : model.page);
        }

        if (shown) return shown;

        var d = document.querySelector(".mfd-pageselect");
        if (!d) return "";

        var group = "";
        var tabs = d.querySelectorAll(".mfd-pageselect-tabs > *");
        for (var i = 0; i < tabs.length; i++) {
            if (classList(tabs[i]).indexOf("active-tab") >= 0) { group = text(tabs[i]); break; }
        }

        var page = "";
        var pgs = d.querySelectorAll(".mfd-pageselect-group .popout-menu-item");
        for (var q = 0; q < pgs.length; q++) {
            if (classList(pgs[q]).indexOf("highlight-select") >= 0 ||
                pgs[q].querySelector(".highlight-select")) { page = text(pgs[q]); break; }
        }

        return (group && page) ? (group + " - " + page) : (group || page);
    };

    // ------------------------------------------------------------------- the EIS
    //
    // The engine strip. THREE gauge shapes, and the readable content differs by shape:
    //
    //   dial        Load % and RPM        - carry a NUMBER (.eis-dial-gauge-value)
    //   text        Fuel Flow             - carries a number (.ff-text)
    //   horizontal  Oil Temp, Oil Press, Coolant Temp, Fuel Temp, Fuel Qty - NO NUMBER
    //
    // The real G1000 draws the horizontal gauges as a needle against a coloured scale with no
    // digits at all, so they are read here as the colour band the needle sits in plus how far
    // along the scale it has travelled (DA40G-10).
    //
    // MSFSBA's own Engine panel gives numbers for these quantities, from the aircraft's sensor
    // L:vars. This is deliberately NOT that, and not a duplicate: it is what the SCREEN shows.
    A.eis = function () {
        var host = firstVisible(".eis");
        if (!host) return [];

        var out = [];
        // ⚠️ .eis-gauge AND .eis-dial-gauge: the XLS strip carries its two dials (MAN IN,
        // RPM), which are the ones with numbers, under the second class.
        var gauges = host.querySelectorAll(".eis-gauge, .eis-dial-gauge");

        for (var i = 0; i < gauges.length; i++) {
            var g = gauges[i];
            if (!visible(g)) continue;

            var labelEl = g.querySelector(".gauge-label") ||
                          g.querySelector(".eis-dial-gauge-label") ||
                          g.querySelector(".ff-label");
            var label = text(labelEl);
            if (!label) continue;

            var lcls = labelEl ? classList(labelEl) : [];
            var alert = lcls.indexOf("warning") >= 0 ? "warning"
                      : lcls.indexOf("caution") >= 0 ? "caution" : "";

            var value = text(g.querySelector(".eis-dial-gauge-value")) ||
                        text(g.querySelector(".ff-text"));

            out.push({
                label: label,
                value: value,
                bands: A.gaugeBands(g),
                scale: A.gaugeScale(g),
                alert: alert
            });
        }

        return out;
    };

    // Where each needle sits on its coloured scale. Returns ONE ENTRY PER NEEDLE, so the
    // two-sided fuel gauges report both tanks instead of collapsing to one reading.
    A.gaugeBands = function (g) {
        var barHost = g.querySelector(".color-bars");
        if (!barHost) return [];

        var barEls = barHost.querySelectorAll(".eis-gauge-bar");
        var bars = [];
        for (var i = 0; i < barEls.length; i++) {
            var r = barEls[i].getBoundingClientRect();
            if (r.width <= 0) continue;
            var c = classList(barEls[i]);
            var colour = c.indexOf("red-bar") >= 0 ? "red"
                       : c.indexOf("yellow-bar") >= 0 ? "yellow"
                       : c.indexOf("green-bar") >= 0 ? "green"
                       : c.indexOf("white-bar") >= 0 ? "white" : "";
            bars.push({ left: r.left, right: r.left + r.width, colour: colour });
        }
        if (!bars.length) return [];

        var scaleLeft = bars[0].left;
        var scaleRight = bars[bars.length - 1].right;
        var span = scaleRight - scaleLeft;

        // The needle is an svg TRANSLATED along the scale. Its bounding box is as wide as
        // the whole gauge, so the box tells you nothing about where the needle points -
        // the offset inside the transform is what locates it, measured from the same
        // origin the bars start at.
        // Select on the transform, never on a class name. A single-needle gauge wraps its
        // svg in ".pointer"; the two-needle fuel gauges wrap theirs in ".pointers >
        // .pointer-one-div" / ".pointer-two-div", which a ".pointer" lookup does not match
        // at all. The one thing every needle on every shape of gauge has is the translateX
        // that positions it.
        var out = [];
        var pointers = g.querySelectorAll("svg[style*='translateX']");
        for (var p = 0; p < pointers.length; p++) {
            var svg = pointers[p];
            var m = /translateX\(\s*(-?[\d.]+)px/.exec(svg.getAttribute("style") || "");
            if (!m) continue;

            var x = scaleLeft + parseFloat(m[1]);
            var colour = "";
            for (var b = 0; b < bars.length; b++) {
                if (x >= bars[b].left && x < bars[b].right) { colour = bars[b].colour; break; }
            }
            // ⚠️ A gap in the scale is not the end of it. The XLS fuel gauge colours 0-1 red, 1-15
            // and 19-25 green and leaves 15-19 bare (panel.xml). Inside the scale with no band is
            // unmarked.
            if (!colour) colour = (x < scaleLeft) ? "below the scale"
                                : (x >= scaleRight) ? "above the scale" : "unmarked";

            out.push({
                colour: colour,
                percent: span > 0 ? Math.round(((x - scaleLeft) / span) * 100) : -1
            });
        }

        return out;
    };

    // Some gauges print their scale as tick labels ("0 5 10 14" on the fuel quantity).
    // Where they do, the ends of that scale turn a percentage along the bar into a
    // quantity, which is the difference between "93 percent along" and "about 13 gallons".
    A.gaugeScale = function (g) {
        var host = g.querySelector(".min-max");
        if (!host) return null;
        var marks = [];
        for (var i = 0; i < host.children.length; i++) {
            var t = text(host.children[i]);
            if (t) marks.push(t);
        }
        return marks.length >= 2 ? { low: marks[0], high: marks[marks.length - 1] } : null;
    };

    // ---------------------------------------------------------------- the page
    //
    // The middle of the screen. Its content is entirely page-dependent - a map, a flight
    // plan, an airport record, a checklist - so it is read by STRUCTURE rather than
    // against a per-page selector list: a per-page list renders nothing at all on any
    // page nobody wrote a branch for, and the pilot cannot tell that from an empty page.

    // One list row as "field, field, field".
    //
    // A row's fields are separate elements ("VCBI", "020" + the degree sign, "0.4 NM"),
    // and running them through spacedText welds the first two together: the last digit of
    // an identifier and the first of a bearing are both digits, so the rule that keeps a
    // clock from becoming "0 : 0 0" also turns VCBI 020 into one token. Reading the
    // FIELDS instead of the text keeps every boundary the screen draws.
    A.fieldsOf = function (row) {
        var parts = [];
        for (var i = 0; i < row.children.length; i++) {
            if (!visible(row.children[i])) continue;
            var t = spacedText(row.children[i]);
            if (t) parts.push(t);
        }
        return parts.length ? parts.join(", ") : spacedText(row);
    };

    // One spelling for one title, so a box and the field walk's `group` can be compared
    // without caring about spacing, case or punctuation ("Date / Time" vs "DATE/TIME").
    function normKey(t) {
        return String(t || "").toUpperCase().replace(/[^A-Z0-9]/g, "");
    }

    // The set of group boxes that contain a registered control.
    //
    // ⚠️ The test is structural — "does this box hold a control" — never "did anyone say the
    // words". The field walk and the box concatenate the same text differently ("Date: 10 -
    // SEP - 26"), so comparing a box's TEXT against the rows already built marks boxes dimmed
    // that the pilot can select perfectly well (ten of them on Aux System Setup).
    // A.M.fields() reports each field's own groupbox title, straight from the view's scroll
    // controller, so the answer comes from the instrument rather than from string similarity.
    //
    // Returns null when the view cannot be asked — and a null `owned` marks NOTHING dimmed,
    // which is the safe direction: a missing answer must never invent unselectable boxes.
    A.ownedGroupTitles = function () {
        var owned = {};
        try {
            var f = A.M.fields() || [];
            if (!f.length) return null;
            for (var i = 0; i < f.length; i++) {
                if (f[i].group) owned[normKey(f[i].group)] = true;
            }
        } catch (e) { return null; }
        return owned;
    };

    /// The flight plan page's VNV profile, a line for each value it has: a blank one is no line. The boxes are the
    /// published source's (MFDFPLVNavProfile). The time box is headed TOD or BOD, whichever comes next.
    /// ⚠️ The window's softkey read-back leaves these names out as moving by themselves (G1000Changes.ChangesOnItsOwn).
    A.vnvLines = function (box) {
        var out = [];
        function value(sel) {
            var t = A.tidy(spacedText(box.querySelector(sel)));
            return /\d/.test(t) ? t : "";
        }
        function add(name, v) { if (v) out.push(name + ": " + v); }

        var fix = A.tidy(spacedText(box.querySelector(".mfd-fpl-vnav-wpt > span")));
        if (!fix.replace(/blank/g, "").trim()) fix = "";
        add("Waypoint", [fix, value(".mfd-fpl-vnav-tgtalt")].filter(function (x) { return x; }).join(", "));

        // "17:26" is minutes and seconds; an hour or more is drawn "1+05".
        var time = value(".mfd-fpl-vnav-tod .mfd-fpl-vnav-value").replace(/^(\d+)\s*\+\s*(\d+)$/, "$1 h $2 min");
        var bottom = /BOD/.test(text(box.querySelector(".mfd-fpl-vnav-tod > label")));
        add(bottom ? "Bottom of descent" : "Top of descent", time && "in " + time);

        add("Target vertical speed", value(".mfd-fpl-vnav-tgtvs .mfd-fpl-vnav-value"));
        add("Path angle", value(".mfd-fpl-vnav-fpa > span"));
        add("Required vertical speed", value(".mfd-fpl-vnav-vsreq .mfd-fpl-vnav-value"));
        add("Vertical deviation", value(".mfd-fpl-vnav-vdev .mfd-fpl-vnav-value"));
        return out;
    };

    /// The ident out of a facility's ICAO key, the way the published source cuts it (IcaoUtils). ⚠️ The key has fixed columns
    /// and need not hold a space (DA40M-5): "WK2KABQMACOL" is the fix MACOL, region K2, at KABQ. One letter for the kind,
    /// two for the region, four for the airport, then the ident; in the longer second form the airport has eight.
    /// <paramref name="struct"/> is the same key as fields, where the facility carries one.
    A.identOf = function (icao, struct) {
        if (struct && struct.ident) return String(struct.ident).trim();
        var s = String(icao || "");
        return s.slice(s.length > 12 ? 11 : 7).trim();
    };

    // ------------------------------------------------- the flight plan's selected waypoint weather
    //
    // The box shows the METAR of what the G1000's cursor is on in the plan (MFDFPLWeather): an airport among the legs, the
    // Origin heading while no departure is loaded, and the Destination heading. Everything else has none.

    /// What the plan's cursor is on: { name, airport }, airport the ident whose METAR the G1000 asks for or "" when it asks for
    /// none; null with nothing selected or no way to tell.
    A.planSelection = function () {
        function airportOf(icao) { return /^A/.test(String(icao || "")) ? A.identOf(icao) : ""; }
        try {
            var page = A.M.get(A.M.vs().openPage);
            var plan = A.M.inst(page.activeFplRef) || A.M.inst(page.fplRef), sel = plan && A.M.get(plan.selectionSub);
            if (!sel) return null;
            if (sel.leg) return { name: sel.name || "", airport: airportOf(sel.leg.fixIcao) };
            var fp = A.M.activePlan();
            var airport = sel.segmentType === "Departure" && !(fp.procedureDetails.departureIndex >= 0) ? airportOf(fp.originAirport)
                        : sel.segmentType === "Destination" ? airportOf(fp.destinationAirport) : "";
            return { name: airport, airport: airport };
        } catch (e) { return null; }
    };

    /// The weather box that is drawn; found by its group box, as an empty one may take no room of its own.
    A.weatherBox = function () {
        var all = document.querySelectorAll(".mfd-fpl-weather");
        for (var i = 0; i < all.length; i++) if (visible(all[i].closest(".groupbox"))) return all[i];
        return null;
    };
    A.weatherText = function () { return text(A.weatherBox()); };

    /// "Selected Waypoint Weather: none selected", "... none for SAF", or the METAR.
    A.weatherRow = function (title) {
        var metar = A.weatherText(), sel = metar ? null : A.planSelection();
        return title + ": " + (metar || (!sel ? "none selected" : "none" + (sel.name ? " for " + sel.name : "")));
    };

    /// For the window's Space key, a JSON string: { box, airport, metar }.
    /// ⚠️ The box keeps the last airport's METAR until the next one's arrives, so the METAR is given only once it is the
    /// selected airport's own: every METAR carries its ident.
    A.weather = function () {
        var box = !!A.weatherBox(), sel = box ? A.planSelection() : null, metar = box ? A.weatherText() : "";
        var airport = sel ? sel.airport : "";
        return JSON.stringify({ box: box, airport: airport, metar: airport && metar.split(/\s+/).indexOf(airport) >= 0 ? metar : "" });
    };

    // Every box of labelled rows under one root, as "Title:" then its rows indented.
    //
    // Shared between pages and dialogs, because the G1000 builds both the same way. A box's
    // title element is LAST in the DOM, so read as plain children the group title comes out at
    // the END of the line ("BRG 020 DIS 0.4 NM Location", in the Direct-To dialog).
    //
    // ⚠️ `owned` is optional and only the page path passes it. When given, it is the set of
    // groupbox titles that contain a REGISTERED CONTROL (from A.M.fields()), and a box
    // outside it is marked ", dimmed" — the G1000 draws it and the knob walks straight past.
    // Dialogs deliberately pass nothing: a dialog box with no registered field would other-
    // wise be announced as unselectable purely because the view models dialogs differently.
    A.groupboxLines = function (root, owned) {
        var lines = [];
        var boxes = root.querySelectorAll(".groupbox");
        for (var b = 0; b < boxes.length; b++) {
            var box = boxes[b];
            if (!visible(box)) continue;

            var boxTitle = text(box.querySelector(".groupbox-title"));
            var vnv = box.querySelector(".mfd-fpl-vnav") ? A.vnvLines(box) : null;
            if (vnv && !vnv.length) { lines.push((boxTitle || "VNV Profile") + ": none"); continue; }
            if (box.querySelector(".mfd-fpl-weather")) { lines.push(A.weatherRow(boxTitle || "Selected Waypoint Weather")); continue; }
            var boxLines = vnv || A.rowsOf(box);

            // An empty box is still drawn, so it is read as its title plus ", empty": the
            // Intersection page's "Reference VOR" and the NDB page's "Frequency" are on screen
            // with nothing in them yet. A box with no title at all is skipped - that is a
            // layout wrapper.
            if (!boxLines.length) {
                if (boxTitle) lines.push(boxTitle + ", empty");
                continue;
            }

            if (boxTitle) lines.push(boxTitle
                + (owned && !owned[normKey(boxTitle)] ? ", dimmed" : "") + ":");
            for (var r = 0; r < boxLines.length; r++) {
                lines.push((boxTitle ? "  " : "") + boxLines[r]);
            }
        }
        return lines;
    };

    // A waypoint entry field, as "ident, place, name": the control the pilot TYPES A WAYPOINT
    // INTO on Direct-To, the flight plan and every WPT page. Read as text it comes out
    // "VCBI__KatunayakeBandaranaike Intl Colombo": the entry box, the city and the facility
    // name with no boundary between them.
    //
    // The ident lives in a SCROLLER, padded to its full width with underscores for the
    // characters not yet entered. Those are placeholder, not content - an ident of VCBI
    // is "VCBI", not "VCBI blank" - so they are trimmed from the end, and a field with
    // nothing in it at all says so.
    A.wptEntry = function (entry) {
        var scroller = entry.querySelector(".input-component-scroller");
        var ident = text(scroller).replace(/_+$/, "");
        if (!ident) ident = "blank";

        // ⚠️ An unfilled part is a row of underscores, not an empty string, so testing it for
        // truthiness keeps it: a VOR with no city would read "I5Q, ________________,
        // FONTANGES".
        //
        // They are DROPPED rather than read as "blank": the ident's blank is news (nothing
        // has been typed yet), but a facility with no city is complete as it stands.
        var filled = function (t) {
            return /[^_\-\s:.\/]/.test(String(t || "")) ? String(t) : "";
        };

        var parts = [ident];
        var place = filled(text(entry.querySelector(".wpt-entry-location")));
        var name = filled(text(entry.querySelector(".wpt-entry-name")));
        if (place) parts.push(place);
        if (name) parts.push(name);
        return parts.join(", ");
    };

    // ------------------------------------------------------- the active flight plan
    //
    // A list of lists, which the generic readers would run into one line. The shape is
    // SEGMENTS, each with a header (Origin, Enroute, the loaded approach, Destination) and
    // its own nested list of legs. The ACTIVE leg, the one the aeroplane is flying to, is
    // classed active-wpt.
    //
    // Placeholder legs are CLASSED hide-element rather than removed, like the CAS window's
    // pre-allocated rows: what is in the DOM is not what is on the screen.
    A.flightPlanRows = function (container) {
        var out = [];
        var host = container.querySelector(".ui-control-list-content");
        if (!host) return out;

        for (var i = 0; i < host.children.length; i++) {
            var seg = host.children[i];
            if (!visible(seg)) continue;

            // spacedText, not text: an unset runway renders as underscores, and the
            // header is where "Origin - RW ______" would otherwise reach the pilot raw.
            var header = spacedText(seg.querySelector(".header-name"));
            if (header) out.push(header + ":");

            var legs = seg.querySelectorAll(".fix-container");
            var any = false;
            for (var g = 0; g < legs.length; g++) {
                var leg = legs[g];
                if (!visible(leg)) continue;
                if (isMarkedHidden(leg)) continue;

                // An empty segment still carries one placeholder leg whose every field
                // is unset. spacedText has already turned those underscores into "blank",
                // so the test is for a row that is nothing BUT blanks.
                var line = A.fieldsOf(leg);
                if (!line) continue;
                if (!line.replace(/blank|[\s,_]/g, "")) continue;

                if (classList(leg).indexOf("active-wpt") >= 0) line += " (active)";
                out.push((header ? "  " : "") + line);
                any = true;
            }
            if (header && !any) out.push("  empty");
        }

        return out;
    };

    // The procedure selection dialogs (Select Departure, Select Arrival, Select Approach) have
    // no groupbox at all, and the generic walk welds them into one run ("DepartureARNE2ZRunway
    // TransitionARNEM: 36L"). This is called from BOTH the boxed reader and the popout-dialog
    // reader, because which one sees it depends on how that dialog happens to be built.
    //
    // The DOM pairs the choices: .slctproc-<what>-label immediately followed by
    // .slctproc-<what>-value, three pairs of them. The children are taken in order and a label
    // claims the value after it, so there is no list of field names to keep up to date.
    A.procChoiceLines = function (root) {
        var out = [];
        if (!root) return out;
        var proc = root.querySelector(".slctproc-container");
        if (!proc || !visible(proc)) return out;

        // Which airport the procedure belongs to comes first. Read through A.wptEntry so it
        // comes out "EHAM, Amsterdam Schiphol" rather than the generic walk's "E HAMblank
        // Amsterdam Schiphol": that box is a per-character scroller.
        var apt = root.querySelector(".wpt-entry");
        if (apt && visible(apt)) {
            var aptLine = A.wptEntry(apt);
            if (aptLine) out.push("Airport: " + aptLine);
        }

        var pendingLabel = "";
        for (var i = 0; i < proc.children.length; i++) {
            var kid = proc.children[i];
            if (!visible(kid)) continue;
            var cls = String(kid.className || "");
            var body = text(kid);
            if (cls.indexOf("-label") >= 0) { pendingLabel = body; continue; }
            if (cls.indexOf("-value") >= 0) {
                out.push((pendingLabel ? pendingLabel + ": " : "") + (body || "blank"));
                pendingLabel = "";
            }
        }

        // ⚠️ The action prompt, "Load?", which says what ENT will do, sits in .slctproc-load
        // NEXT TO the label/value block, not inside it, so walking the container's children
        // does not find it.
        //
        // It is CLASSED hide-element until the selection is loadable, so reading it
        // unconditionally would promise an action that is not on offer.
        var load = root.querySelector(".slctproc-load");
        if (load && visible(load)) {
            var prompt = text(load);
            if (prompt) out.push(prompt);
        }

        return out;
    };

    /// The visible FIELDS of a box, in order: an element holding only inline content (text,
    /// spans, images) is one field ("229" + "°" is "229°"), a block holding blocks is walked
    /// into. A short word-only field followed by one with a value becomes "LABEL: value", which
    /// is how the VNV profile pairs "VS TGT" with "-493 FPM". <paramref name="skip"/> (the box
    /// title) is left out.
    A.leafFields = function (root, skip, raw) {
        var fields = [];
        var walk = function (el) {
            if (!el || el === skip || !visible(el)) return;
            var kids = el.children, block = false;
            for (var i = 0; i < kids.length; i++) {
                var tag = kids[i].tagName;
                if (tag !== "SPAN" && tag !== "IMG" && tag !== "svg" && tag !== "BR") { block = true; break; }
            }
            if (!block) {
                var t = spacedText(el);
                if (t) fields.push(t);
                return;
            }
            for (var j = 0; j < kids.length; j++) walk(kids[j]);
        };
        walk(root);
        if (raw) return fields;

        var paired = [];
        for (var k = 0; k < fields.length; k++) {
            var f = fields[k], n = fields[k + 1];
            var isLabel = f.length <= 14 && !/\d/.test(f) && /^[A-Z][A-Z .\/]*$/.test(f);
            if (isLabel && n !== undefined && (/\d/.test(n) || /^(_|blank)/.test(n))) {
                paired.push(f + ": " + n);
                k++;
            } else paired.push(f);
        }
        return paired;
    };

    A.rowsOf = function (box) {
        var out = [];

        var fpln = box.querySelector(".mfd-fpln-container");
        if (fpln) {
            var planned = A.flightPlanRows(fpln);
            if (planned.length) return planned;
        }

        // The procedure selection dialogs: see procChoiceLines.
        var procLines = A.procChoiceLines(box);
        if (procLines.length) return procLines;

        // Waypoint entry fields first: they are the typed-into controls, and the generic
        // readers weld their three parts together.
        var entries = box.querySelectorAll(".wpt-entry");
        if (entries.length) {
            for (var e = 0; e < entries.length; e++) {
                if (!visible(entries[e])) continue;
                var line = A.wptEntry(entries[e]);
                if (line) out.push(line);
            }
            if (out.length) return out;
        }

        // A procedure's leg sequence is a list that is not built as one (DA40G-13): the legs of
        // a SID, STAR or approach sit in a plain container rather than a ui-control-list, so
        // they are read per .proc-sequence-item.
        var legs = box.querySelectorAll(".proc-sequence-item");
        if (legs.length) {
            for (var g = 0; g < legs.length; g++) {
                if (!visible(legs[g])) continue;
                var leg = A.fieldsOf(legs[g]);
                if (leg) out.push(leg);
            }
            if (out.length) return out;
        }

        // Every scrollable G1000 list - nearest airports, intersections, VORs, NDBs, the
        // flight plan - is built the same way, so ONE generic selector serves all of them
        // and a page nobody anticipated still reads as a list rather than a paragraph.
        var listHost = box.querySelector(".ui-control-list-content");
        if (listHost) {
            for (var L = 0; L < listHost.children.length; L++) {
                var item = listHost.children[L];
                if (!visible(item)) continue;
                var line = A.fieldsOf(item);
                if (!line) continue;
                if (classList(item).indexOf("highlight-select") >= 0 ||
                    item.querySelector(".highlight-select")) line += ", selected";
                out.push(line);
            }
            if (out.length) return out;
        }

        // The Navigraph Flight Plan Catalog. Its plan list is a plain stack of divs under
        // an overflow-hidden scroller - 99 numbered slots, most of them "_ _ _ _/_ _ _ _" -
        // with two status overlays ("Loading flights...", "Importing...") mounted beside
        // them and shown only while true. One row per plan, the empty tail collapsed, and an
        // overlay only when it is actually up.
        var stack = box.querySelector("[class*='overflow-hidden']");
        if (stack) {
            var overlays = [];
            var listEl = null;
            for (var sc = 0; sc < stack.children.length; sc++) {
                var kid = stack.children[sc];
                if (!visible(kid)) continue;
                if (/absolute/.test(String(kid.className))) { var ot = text(kid); if (ot) overlays.push(ot); }
                else if (!listEl && kid.children.length >= 5) listEl = kid;
            }
            for (var o = 0; o < overlays.length; o++) out.push(overlays[o]);
            if (listEl) {
                var firstEmpty = -1, filled = 0;
                for (var li = 0; li < listEl.children.length; li++) {
                    var item = listEl.children[li];
                    if (!visible(item)) continue;
                    var it = text(item);
                    if (!it) continue;
                    // "1EGNX/EGHI" - the slot number and the plan run together in the DOM.
                    it = it.replace(/^(\d+)(?=\S)/, "$1 ");
                    if (/_ _/.test(it)) { if (firstEmpty < 0) firstEmpty = li + 1; continue; }
                    filled++;
                    var line = it;
                    if (classList(item).indexOf("highlight-select") >= 0 ||
                        item.querySelector(".highlight-select")) line += ", selected";
                    out.push(line);
                }
                if (firstEmpty > 0) out.push(firstEmpty + " to " + listEl.children.length + " empty");
            }
            if (out.length) return out;
        }

        // A box of label / value pairs in plain flex rows ("Departure EGNX"), which the
        // one-level walk welds into "Departure EGNX Destination EGHI Total Distance ...".
        var pairs = box.querySelectorAll("div.flex");
        var pairLines = [];
        for (var pr = 0; pr < pairs.length; pr++) {
            var spans = pairs[pr].children;
            if (spans.length !== 2 || !visible(pairs[pr])) continue;
            if (spans[0].tagName !== "SPAN" || spans[1].tagName !== "SPAN") continue;
            var pl = text(spans[0]), pv = text(spans[1]);
            if (!pl && !pv) continue;
            pairLines.push(pl + ": " + (pv || "blank"));
        }
        if (pairLines.length >= 2) return pairLines;

        // The labelled rows, as "setting: value". A row's own class tokens are whole words, so
        // ".mfd-system-setup-row" selects the ROWS and never their ".mfd-system-setup-row-title",
        // "-left" or "-right" parts, which would emit every field three times over.
        var rows = box.querySelectorAll(".mfd-system-setup-row, .mfd-setup-row, " +
                                        ".popout-menu-item, .mfd-status-row");
        for (var i = 0; i < rows.length; i++) {
            var row = rows[i];
            if (!visible(row)) continue;

            // A row is up to THREE things: a left-hand toggle, a title, and the value
            // that follows the title inside the same container. The toggle is never read as
            // the value: the transition alert is set to 18000 FT and is switched off, two facts.
            var titleEl = row.querySelector(".mfd-system-setup-row-title");
            var title = text(titleEl);

            var value = spacedText(row.querySelector(".mfd-system-setup-row-right"));
            if (!value && titleEl && titleEl.parentElement) {
                // The value has no element of its own; it is whatever the title's own
                // container says after the title.
                var whole = spacedText(titleEl.parentElement);
                if (title && whole.indexOf(title) === 0) value = whole.substring(title.length).trim();
            }

            var toggle = spacedText(row.querySelector(".arrow-toggle-value")) ||
                         spacedText(row.querySelector(".mfd-system-setup-row-left"));

            var line = (title && value) ? (title + ": " + value)
                     : (title && toggle) ? (title + ": " + toggle)
                     : spacedText(row);
            if (!line) continue;
            if (title && value && toggle && toggle !== value) line += ", " + toggle;

            var cls = classList(row);
            if (cls.indexOf("text-disabled") >= 0) line += ", dimmed";
            if (cls.indexOf("highlight-select") >= 0 ||
                row.querySelector(".highlight-select")) line += ", selected";

            out.push(line);
        }

        // A box with no rows of its own still has content worth reading - render it as
        // one line rather than dropping the box on the floor. The title is stripped from
        // EITHER end: it leads in a setup box and TRAILS in a dialog box, where the title
        // element is the last child.
        if (!out.length) {
            // Field by field first, because the spaced walk below glues digit runs across
            // fields (the Reference VOR box, "GRZ 116.00229°15.0 NM").
            // Only where the plain reading welds: a box whose fields read the same spaced as
            // joined ("Graz AUSTRIA 1103 FT", "N 46°49.80' E 015°08.05'") keeps the plain
            // reading, because pairing an all-capital word with the number after it there
            // would make "AUSTRIA: 1103 FT".
            var titleEl0 = box.querySelector(".groupbox-title");
            var leafs = A.leafFields(box, titleEl0, true);
            var plainBox = spacedText(box);
            var plainTitle = text(titleEl0);
            if (plainTitle && plainBox.indexOf(plainTitle) === 0) plainBox = plainBox.substring(plainTitle.length).trim();
            else if (plainTitle && plainBox.lastIndexOf(plainTitle) === plainBox.length - plainTitle.length)
                plainBox = plainBox.substring(0, plainBox.length - plainTitle.length).trim();
            if (leafs.length >= 2 && leafs.join(" ").replace(/\s+/g, " ") !== plainBox.replace(/\s+/g, " ")) {
                out.push(A.leafFields(box, titleEl0).join(", "));
                return out;
            }

            var whole = spacedText(box);
            var bt = text(box.querySelector(".groupbox-title"));
            if (whole && bt) {
                if (whole.indexOf(bt) === 0) whole = whole.substring(bt.length).trim();
                else if (whole.length > bt.length &&
                         whole.lastIndexOf(bt) === whole.length - bt.length) {
                    whole = whole.substring(0, whole.length - bt.length).trim();
                }
            }
            if (whole) out.push(whole);
        }

        return out;
    };

    // ------------------------------------------------------ the electronic checklist
    //
    // The DA40's own AFM checklist, on the MFD. It is fully operable, verified live. The
    // interaction is a three-step the softkey labels do not spell out:
    //
    //   CHECKLIST or GROUP softkey  - arms the selector
    //   FMS knob                    - steps through the choices
    //   ENT                         - commits
    //
    // and NEXT ITEM walks the items. The middle step is invisible in the DOM - the DA40's
    // plugin does not redraw the title until ENT commits. That is the aircraft's own
    // behaviour, not a scrape limitation.
    //
    // Three kinds of line, and they are not interchangeable:
    //   .Da40-checklist-checkbox  a CHECKABLE action ("Electric master....OFF")
    //   .Da40-checklist-text      a note or a condition ("If External Power will be used:")
    //   .checklist-focus          the item the cursor is on

    // The two checklist SELECTION popups, each a ui-control-list with one element per item.
    // The selected item carries "highlight-select" (NOT "checklist-focus", which is the
    // display list's own marker - they are different lists with different classes).
    A.checklistSelection = function () {
        // ⚠️ Ask the instrument whether the popup is open. Both selection lists stay in the
        // DOM with offsetParent set AND opacity 1 long after they are closed (measured on the
        // live MFD), and gating on the checklist PAGE is not enough: the closed popup would be
        // read while the pilot moves through a checklist. Each popup is a registered VIEW, so
        // the view key is the only honest signal.
        var open = A.M.viewKey();
        if (open === "Da40NgChecklistSelectionPopup" ||
            open === "Da40NgChecklistCategorySelectionPopup" ||
            open === "Da40ChecklistSelectionPopup" ||
            open === "Da40ChecklistCategorySelectionPopup") {
            // Open - fall through and read it.
        } else if (open) {
            // The model answered, and it is not a selection popup. Nothing to report.
            return [];
        } else if (!firstVisible(".Da40-checklist-page-container")) {
            // No model (the instrument is not up yet); the page container is the fallback.
            return [];
        }

        // Order matters. Choosing a GROUP opens the CHECKLIST list ON TOP of it, and both stay
        // visible (measured live), so the deeper popup must be tested FIRST, or the pilot is
        // read the list they have already left while the knob moves a different one.
        var specs = [
            [".Da40-checklist-selection-list", "checklist"],
            [".Da40-checklist-category-selection-list", "checklist group"]
        ];

        for (var s = 0; s < specs.length; s++) {
            var host = firstVisible(specs[s][0]);
            if (!host) continue;

            var content = host.querySelector(".ui-control-list-content");
            if (!content) continue;

            var lines = ["Select a " + specs[s][1] + ":"];
            var selected = null;

            for (var i = 0; i < content.children.length; i++) {
                var item = content.children[i];
                if (!visible(item)) continue;

                var label = text(item);
                if (!label) continue;

                var chosen = classList(item).indexOf("highlight-select") >= 0;
                if (chosen) selected = label;
                lines.push(label + (chosen ? " (selected)" : ""));
            }

            if (lines.length === 1) continue;

            // Lead with the selection so a pilot who only hears the first line still
            // learns where the knob is, then let them arrow the whole list.
            if (selected) lines.splice(1, 0, "Currently on: " + selected);
            return lines;
        }

        return [];
    };

    /// Whether a checklist row is ticked: its checkbox carries `completed`.
    A.checklistItemDone = function (item) {
        var box = item && item.querySelector ? item.querySelector(".Da40-checklist-checkbox") : null;
        return !!(box && classList(box).indexOf("completed") >= 0);
    };

    /// A checklist line that is no action, as { text, heading }. The aircraft's own LEGEND checklist gives the symbols:
    /// ">" is a first level decision, "?" a second level one and "#" a third, and as many of the symbol as there are
    /// possible conditions, so ">> If in green range:" is one of two at the first level.
    ///
    /// Only a line with a symbol is a condition. The same bold type without one is a heading ("RESTART", "During flight:"),
    /// unless it is a whole sentence; and a WARNING, CAUTION or NOTE already says what it is.
    A.checklistNote = function (item, words) {
        var m = /^(>+|\?+|#+)\s*(.+)$/.exec(words);
        if (m) {
            var level = ">?#".indexOf(m[1].charAt(0)) + 1;
            return { text: "condition" + (level > 1 ? " level " + level : "") + (m[1].length > 1 ? ", one of " + m[1].length : "") + ": " + m[2],
                     heading: false };
        }
        if (/^(WARNING|CAUTION|NOTE)\b/i.test(words)) return { text: words, heading: false };
        if (item.querySelector(".Da40-checklist-subtitle, .Da40-checklist-section-title") && !/\.$/.test(words)) return { text: words, heading: true };
        return { text: "note: " + words, heading: false };
    };

    A.checklistPage = function (p) {
        // A selection popup sits ON TOP of the page, so it must be answered first or the
        // pilot is read the checklist behind the list they are actually navigating.
        var picking = A.checklistSelection();
        if (picking.length) return picking;

        var host = p.querySelector(".Da40-checklist-page-container");
        if (!host) return [];

        var lines = [];
        var category = text(host.querySelector(".checklist-category"));
        var title = text(host.querySelector(".checklist-title"));
        if (category) lines.push("Checklist group: " + category);
        if (title) lines.push("Checklist: " + title);

        var listHost = host.querySelector(".Da40-checklist-display-list .ui-control-list-content");
        if (listHost) {
            for (var i = 0; i < listHost.children.length; i++) {
                var item = listHost.children[i];
                if (!visible(item)) continue;

                var box = item.querySelector(".Da40-checklist-checkbox");
                var raw = text(box || item);
                if (!raw) continue;

                // The leader is a run of dots holding the action out to the right margin.
                // Read literally a screen reader says "dot" forty times, so it collapses
                // to the pause it is drawn to be.
                var line = raw.replace(/\.{2,}/g, " ... ").replace(/\s+/g, " ").trim();

                if (!box) line = A.checklistNote(item, line).text;

                var cls = classList(item);
                if (cls.indexOf("checklist-focus") >= 0) line += " (current)";
                // The tick is on the checkbox, not the row: `completed` is a class of
                // .Da40-checklist-checkbox.
                if (A.checklistItemDone(item)) line += ", checked";

                lines.push("  " + line);
            }
        }

        var done = host.querySelector(".Da40-checklist-completed-label");
        if (done && visible(done)) lines.push(text(done));
        var next = host.querySelector(".Da40-next-checklist-label");
        if (next && visible(next)) lines.push(text(next));

        return lines;
    };

    /// Collapses a line that is immediately repeated. The engine page draws Load % twice
    /// - once in the EIS strip and once in the page body - and a screen reader reading
    /// "Load %: 4  Load %: 4" sounds like a stutter or a fault rather than two gauges.
    /// Adjacent only: two identical values far apart on a page are two real readings.
    A.dedupeAdjacent = function (lines) {
        var out = [];
        for (var i = 0; i < lines.length; i++) {
            if (i > 0 && lines[i] === lines[i - 1]) continue;
            out.push(lines[i]);
        }
        return out;
    };

    A.engineGaugeLine = function (g) {
        // A TEXT gauge keeps its label and value in their own nodes under different class
        // names again (.ff-label / .ff-text), so the generic pair below misses it.
        var ffLabel = g.querySelector(".ff-label");
        var ffText = g.querySelector(".ff-text");
        if (ffLabel && ffText) {
            return text(ffLabel) + ": " + text(ffText);
        }

        // A DOUBLE gauge is the fuel pair - one gauge, TWO needles, left tank and right.
        // Its .gauge-text holds .left-value, .label and .right-value as separate nodes, so
        // reading the parent welds three readings into one number: "41°C34" is two tank
        // temperatures of 41 and 34.
        var left = g.querySelector(".left-value");
        var right = g.querySelector(".right-value");
        if (left && right) {
            // Named as the display names it, or it is two bare numbers. The fuel box draws a
            // temperature pair labelled only "°C" and a quantity pair whose name ("Main") is a
            // .gauge-label and whose unit ("Gal") is the scale's last tick label. AFM 7: "Fuel
            // temp. left & right tank", so left and right are the AFM's own words.
            var mid = g.querySelector(".gauge-text > .label");
            var unit = mid ? text(mid) : "";
            if (/^°/.test(unit)) unit = "Temperature " + unit;
            if (!unit) {
                var name = text(g.querySelector(".gauge-label"));
                var ticks = g.querySelectorAll(".tick-labels > *");
                var tickUnit = ticks.length ? text(ticks[ticks.length - 1]) : "";
                if (/^\d/.test(tickUnit)) tickUnit = "";
                unit = [name, tickUnit].filter(function (x) { return x; }).join(" ");
            }
            return (unit ? unit + ": " : "") + "left " + text(left) + ", right " + text(right);
        }

        var label = g.querySelector(".gauge-label");
        var value = g.querySelector(".gauge-value");
        if (label && value) {
            var l = text(label), v = text(value);
            if (l || v) return (l ? l + ": " : "") + v;
        }

        var texts = g.querySelectorAll(".gauge-text");
        if (texts.length >= 2) {
            // The XLS's Electrical block: label in one node, value in the next.
            var tl = text(texts[0]), tv = text(texts[1]);
            if (tl || tv) return (tl ? tl + ": " : "") + tv;
        }

        var welded = g.querySelector(".gauge-text");
        if (welded) {
            var t = text(welded);
            // The value is the trailing number, optionally signed and decimal. Anchored at
            // the END so a label containing digits ("Fuel Qty Gal") keeps them.
            var m = t.match(/^(.*?)([+-]?\d+(?:\.\d+)?)$/);
            if (m && m[1].trim()) return m[1].trim() + ": " + m[2];
            if (t) return t;
        }

        var whole = text(g);
        return whole || "";
    };

    /// The MFD ENGINE page, read a field at a time.
    ///
    /// Its lower half is four boxes - Fluids, Electrical, Fuel System, Fuel Calculator. The
    /// generic walk would render each box as ONE line, in which no value can be arrowed to and
    /// two numbers run together into a third that does not exist.
    ///
    /// Every value on the page is an .engine-page-gauge, and there are exactly two shapes:
    /// a VERTICAL gauge splits into .gauge-label and .gauge-value, and a HORIZONTAL one
    /// welds both into a single .gauge-text ("Volts28.2"), which has to be split on the
    /// numeric tail because the DOM offers no boundary. The fuel calculator uses its own
    /// .fuel-calculator-field, label and value already separate.
    ///
    /// <paramref name="live"/>, when given, collects the lines that change on their own, by the element
    /// they came from (DA40G-2): every gauge, and every calculator field but the first. That one, Gallons
    /// Remain on both variants, is the value DEC, INC and RST Fuel set.
    A.enginePageLines = function (p, live) {
        var boxes = [
            [".fluids-container", ".fluids-container-label"],
            [".electrical-container", ".electrical-container-label"],
            [".fuel-system-container", ".fuel-system-container-label"],
            [".fuel-calculator-container", ".fuel-calculator-label"]
        ];

        var lines = [];
        function add(line, settable) {
            lines.push(line);
            if (live && !settable) live.push(line);
        }

        for (var b = 0; b < boxes.length; b++) {
            var box = p.querySelector(boxes[b][0]);
            if (!box || !visible(box)) continue;

            var heading = text(box.querySelector(boxes[b][1]));
            if (heading) lines.push(heading);

            var fields = box.querySelectorAll(".fuel-calculator-field");
            if (fields.length) {
                for (var f = 0; f < fields.length; f++) {
                    if (!visible(fields[f])) continue;
                    var kids = fields[f].children;
                    if (kids.length >= 2) {
                        var fl = text(kids[0]), fv = text(kids[1]);
                        if (fl || fv) add("  " + fl + ": " + fv, f === 0);
                    } else {
                        var ft = text(fields[f]);
                        if (ft) add("  " + ft, f === 0);
                    }
                }
                continue;
            }

            var gauges = box.querySelectorAll(".engine-page-gauge");
            for (var i = 0; i < gauges.length; i++) {
                if (!visible(gauges[i])) continue;
                var line = A.engineGaugeLine(gauges[i]);
                if (line) add("  " + line);
            }
        }

        return lines;
    };

    // The XLS engine page, a different page from the NG's (.da40-engine-page): six dials, two
    // of them DOUBLE (Oil = temperature and pressure, Fuel = flow and pressure) whose labels
    // are the UNITS with the name in a sibling .oil-label / .fuel-label; then the EGT and CHT
    // bar charts, which carry NO digits at all - the bars are drawn from L:DISP_EGT:n /
    // L:DISP_CHT:n and those are read back, which is exactly the number each bar's height
    // encodes - then the electrical block, the fuel calculator and the Hobbs-style total time.
    // `live` as in A.enginePageLines; the lean assist's state is a softkey's too, so it is not in it.
    A.xlsEnginePageLines = function (p, live) {
        if (classList(p).indexOf("da40-engine-page") < 0) return [];
        var lines = [];
        function add(line, settable) {
            lines.push(line);
            if (live && !settable) live.push(line);
        }

        // The dials, in screen order. A centre dial carries its own label; a double dial
        // carries units, and its NAME is the .oil-label / .fuel-label sibling - the first
        // double is Oil, the second Fuel, which is the order the page draws them in.
        var groupNames = [text(p.querySelector(".oil-label")) || "Oil",
                          text(p.querySelector(".fuel-label")) || "Fuel"];
        var doubles = 0;
        var container = p.querySelector(".gauge-container") || p;
        for (var c = 0; c < container.children.length; c++) {
            var kid = container.children[c];
            if (!visible(kid)) continue;
            if (classList(kid).indexOf("double-gauge-page") >= 0) {
                var halves = kid.querySelectorAll(".dial-gauge-parent");
                var parts = [];
                for (var h = 0; h < halves.length; h++) {
                    var hl = text(halves[h].querySelector(".dial-gauge-label-left")) ||
                             text(halves[h].querySelector(".dial-gauge-label-right"));
                    var hv = text(halves[h].querySelector(".dial-gauge-value-left")) ||
                             text(halves[h].querySelector(".dial-gauge-value-right"));
                    if (hv || hl) parts.push((hv || "no reading") + (hl ? " " + hl : ""));
                }
                var name = groupNames[Math.min(doubles, groupNames.length - 1)];
                doubles++;
                if (parts.length) add(name + ": " + parts.join(", "));
            } else if (classList(kid).indexOf("dial-gauge-parent") >= 0) {
                var dl = text(kid.querySelector(".dial-gauge-label-center"));
                var dv = text(kid.querySelector(".dial-gauge-value-center"));
                if (dl || dv) add((dl ? dl + ": " : "") + (dv || "no reading"));
            }
        }

        // The bar charts: the numbers the bars are drawn from, and the assist state.
        var temps = p.querySelector(".temperature-container");
        if (temps && visible(temps)) {
            lines.push(text(temps.querySelector(".temperature-container-label")) || "Temperature");
            var egt = [], cht = [];
            for (var n = 1; n <= 4; n++) {
                egt.push(n + ": " + A.lvar("L:DISP_EGT:" + n, 0));
                cht.push(n + ": " + A.lvar("L:DISP_CHT:" + n, 0));
            }
            var egtLabel = text(temps.querySelector(".egt-bar-chart .bar-chart-label")) || "EGT °F";
            var chtLabel = text(temps.querySelector(".cht-bar-chart .bar-chart-label")) || "CHT °F";
            add("  " + egtLabel + " - cylinder " + egt.join(", "));
            add("  " + chtLabel + " - cylinder " + cht.join(", "));
            // ⚠️ Each chart has its own delta-from-peak, and the first one in the DOM is the
            // hidden one: the EGT chart's block is display:none outside lean assist while the
            // CHT chart's is on screen. Walk both, name which chart each belongs to, and emit
            // only the ones actually showing.
            var charts = [[".egt-bar-chart", egtLabel], [".cht-bar-chart", chtLabel]];
            for (var ch = 0; ch < charts.length; ch++) {
                var host = temps.querySelector(charts[ch][0]);
                var peak = host && host.querySelector(".bar-chart-delta-peak");
                if (!peak || !visible(peak)) continue;
                add("  " + charts[ch][1] + " " +
                    (text(peak.querySelector(".delta-peak-label")) || "Delta peak:") + " " +
                    (text(peak.querySelector(".delta-peak-value")) || ""));
            }
            lines.push("  Lean assist: " + (A.lvar("L:DISP_LEAN_ASSIST", 0) > 0.5 ? "on" : "off"));
        }

        // Electrical and the fuel calculator share the NG's box reader; total time is its own.
        var boxes = [
            [".electrical-container", ".electrical-container-label"],
            [".fuel-calculator-container", ".fuel-calculator-label"]
        ];
        for (var b = 0; b < boxes.length; b++) {
            var box = p.querySelector(boxes[b][0]);
            if (!box || !visible(box)) continue;
            var heading = text(box.querySelector(boxes[b][1]));
            if (heading) lines.push(heading);
            var fields = box.querySelectorAll(".fuel-calculator-field");
            for (var f = 0; f < fields.length; f++) {
                if (!visible(fields[f])) continue;
                var fk = fields[f].children;
                if (fk.length >= 2) add("  " + text(fk[0]) + ": " + text(fk[1]), f === 0);
            }
            var gauges = box.querySelectorAll(".engine-page-gauge");
            for (var i = 0; i < gauges.length; i++) {
                if (!visible(gauges[i])) continue;
                var line = A.engineGaugeLine(gauges[i]);
                if (line) add("  " + line);
            }
        }
        var total = p.querySelector(".total-time-container");
        if (total && visible(total)) {
            var spans = total.querySelectorAll("span");
            var tl = spans.length ? text(spans[0]) : "Total Time";
            var tv = text(total.querySelector(".total-time-value"));
            add((text(total.querySelector(".total-time-container-label")) || "Total Time") +
                (tl && tv ? " - " + tl + ": " + tv : ""));
        }
        return lines;
    };

    /// A local variable read from inside the instrument - allowed, unlike a WRITE, which
    /// silently no-ops from an injected agent. Rounded, because these are gauge figures.
    A.lvar = function (name, fallback) {
        try {
            var v = SimVar.GetSimVarValue(name, "number");
            return (typeof v === "number" && isFinite(v)) ? Math.round(v) : fallback;
        } catch (e) { return fallback; }
    };

    /// The open page's text. <paramref name="live"/>, when given, collects the lines of an engine page that
    /// change on their own (A.enginePageLines); it stays empty on any other page.
    A.page = function (live) {
        var p = document.querySelector(".mfd-page.open");
        if (!p || !visible(p)) return [];

        var lines = [];

        var checklist = A.checklistPage(p);
        if (checklist.length) return checklist;

        var xls = A.xlsEnginePageLines(p, live);
        if (xls.length) return xls;

        // The NG's full engine page draws DIALS, and prints the numbers the strip does not:
        // oil pressure in bar, oil, coolant and gearbox temperatures, volts, amps and the
        // service hours. It uses a DIFFERENT markup from the strip beside it
        // (".dial-gauge-parent" with centred label and value elements, not ".eis-gauge"),
        // so the strip's reader finds nothing here.
        var dials = p.querySelectorAll(".dial-gauge-parent");
        if (dials.length) {
            for (var g = 0; g < dials.length; g++) {
                if (!visible(dials[g])) continue;
                var dl = text(dials[g].querySelector(".dial-gauge-label-center")) ||
                         text(dials[g].querySelector(".eis-dial-gauge-label"));
                var dv = text(dials[g].querySelector(".dial-gauge-value-center")) ||
                         text(dials[g].querySelector(".eis-dial-gauge-value"));
                if (!dl && !dv) continue;
                lines.push(dl ? (dl + ": " + (dv || "no reading")) : dv);
                if (live) live.push(lines[lines.length - 1]);
            }

            // The rest of the page - the labelled blocks the dials sit among - read one
            // level down, skipping anything a dial has already answered for.
            //
            // ⚠️ And skipping the engine page's four gauge boxes, which enginePageLines reads a
            // gauge at a time. The NG's engine page has Oil dials (since COWS 1.2.0), so it
            // comes down THIS branch and not to the engine reader below.
            var engineBoxes = ".fluids-container, .electrical-container, " +
                              ".fuel-system-container, .fuel-calculator-container";
            var host = p.children.length === 1 ? p.children[0] : p;
            for (var k = 0; k < host.children.length; k++) {
                var kid = host.children[k];
                if (!visible(kid)) continue;
                if (kid.querySelector(".dial-gauge-parent") ||
                    classList(kid).indexOf("dial-gauge-parent") >= 0) continue;
                if (kid.matches(engineBoxes) || kid.querySelector(engineBoxes)) continue;
                var kl = spacedText(kid);
                if (kl) lines.push(kl);
                if (kl && live) live.push(kl);
            }
            var boxesBesideDials = A.enginePageLines(p, live);
            for (var eb = 0; eb < boxesBesideDials.length; eb++) lines.push(boxesBesideDials[eb]);
            if (lines.length) return A.dedupeAdjacent(lines);
        }

        // The engine page before the grouped pages: its four boxes are gauges, not
        // group-boxes, so the grouped reader below renders each box as one welded line.
        var engine = A.enginePageLines(p, live);
        if (engine.length) return A.dedupeAdjacent(engine);

        // The setup, status and utility pages are built as boxes of labelled rows, and the
        // generic one-level walk renders each COLUMN as a single paragraph in which no
        // individual setting can be arrowed to.
        var boxed = A.groupboxLines(p, A.ownedGroupTitles());
        if (boxed.length) return boxed;

        // Prefer the page's own row-like structures where it has them: a flight plan and
        // a nearest list ARE lists, and reading them as one blob loses every boundary.
        var rowSel = ".fpl-list-item, .mfd-fpl-row, .checklist-item, .nearest-list-item, " +
                     ".mfd-list-item, .selectable-item";
        var rows = p.querySelectorAll(rowSel);
        if (rows.length) {
            for (var i = 0; i < rows.length; i++) {
                if (!visible(rows[i])) continue;
                var t = spacedText(rows[i]);
                if (!t) continue;
                var cls = classList(rows[i]);
                if (cls.indexOf("selected") >= 0 || cls.indexOf("highlight-select") >= 0) {
                    t += " (selected)";
                }
                lines.push(t);
            }
            if (lines.length) return lines;
        }

        // Otherwise walk one level of children, which keeps a form's fields on separate
        // rows instead of welding them into a paragraph.
        var host = p.children.length === 1 ? p.children[0] : p;
        for (var c = 0; c < host.children.length; c++) {
            if (!visible(host.children[c])) continue;
            var line = spacedText(host.children[c]);
            if (line) lines.push(line);
        }
        if (!lines.length) {
            var whole = spacedText(p);
            if (whole) lines.push(whole);
        }
        return lines;
    };

    // ---------------------------------------------------------------- pressing
    //
    // What a softkey press does is either CYCLE A VALUE in place (CDI steps GPS, VOR1, VOR2, and
    // the current one shows in softkey-tab-value) or REPLACE ALL TWELVE KEYS with a
    // sub-menu — verified live: pressing 4, "PFD Opt", turned the row into
    // SVT / blank / Wind / DME / Bearing 1 / blank / Bearing 2 / blank / ALT Units /
    // STD Baro / Back / Alerts, and pressing 11, "Back", restored it. So the menu is a
    // TREE, and the way out is always a Back key somewhere in the row rather than a
    // separate gesture.
    //
    // Blank slots are real and are reported as blank: on that sub-page keys 2, 6 and 8 do
    // nothing.
    // ⚠️ The agent has no function for a softkey, and must not get one: G1000Window sends
    // softkeys over SimConnect, see the split described below.

    // ---------------------------------------------------- the BEZEL, not the keys
    //
    // Everything on the bezel that is NOT a softkey: the FMS knob, MENU, ENT, CLR,
    // Direct-To, FPL, PROC, the range knob and the map joystick.
    //
    // These do not arrive over SimConnect, and the softkeys and the radio knob TURNS do
    // (DA40G-1). Measured: `1 (>H:AS1000_MFD_SOFTKEYS_11)` through the ordinary calculator
    // path exits the checklist, while `1 (>H:AS1000_MFD_FMS_Lower_DEC)` down the same path
    // changes nothing at all, with a uniquifying prefix or without. Fired in-page through the
    // instrument's own onInteractionEvent they all work.
    //
    // The instrument element is the one custom tag that carries the handler: wtg1000-pfd on
    // one screen, wtg1000-mfd on the other.
    A.key = function (name) {
        var el = document.querySelector("wtg1000-mfd") || document.querySelector("wtg1000-pfd");
        if (!el || typeof el.onInteractionEvent !== "function") return "no instrument";
        try {
            el.onInteractionEvent([name]);
            return "ok";
        } catch (e) {
            return "error " + e;
        }
    };

    /// What the aeroplane resolved the typed ident to, once its search has run.
    A.typedResult = function () {
        // A facility with no city or name (an intersection) pads both with underscores. They
        // are dropped: an intersection's ident is the whole of its name.
        try {
            return A.tidy(A.M.typed()).replace(/(,\s*blank)+$/, "");
        } catch (e) { return "error " + e; }
    };

    /// The page map, as "Group|Page|Key" rows. An empty key means the stock G1000 draws
    /// the name but never built the page.
    A.pageList = function () {
        var out = [];
        try {
            var map = A.M.pageMap();
            for (var g = 0; g < map.length; g++) {
                for (var p = 0; p < map[g].pages.length; p++) {
                    // Stubs are left out of the page box (DA40G-6). Fifteen of this G1000's
                    // thirty-two advertised pages have an EMPTY KEY: the instrument draws their
                    // names and never built them, and an entry that cannot be gone to is a dead
                    // key with a name on it.
                    if (!map[g].pages[p].key) continue;
                    out.push(map[g].group + "|" + map[g].pages[p].name + "|" + map[g].pages[p].key);
                }
            }
        } catch (e) { }
        return out.join(String.fromCharCode(10));
    };

    /// Opens a page or a PFD window directly: "ok", or why not.
    A.goPage = function (key) {
        try { return A.M.goPage(key); } catch (e) { return "error " + e; }
    };

    // ================================================== THE INSTRUMENT'S OWN VIEW MODEL
    //
    // Everything above this line reads the G1000 by looking at its MARKUP. That is right
    // for gauges and text and wrong for STATE such as the cursor, which each page paints
    // with a different class name (DA40G-4).
    //
    // The G1000 is a JavaScript instrument and keeps that state in an object that can be
    // asked. `wtg1000-mfd` IS the instrument, and it carries a `viewService` that owns
    // every page and dialog; each of those owns a scroll controller that knows
    //
    //   whether the cursor is on ....... getIsScrollEnabled()
    //   which field it is on ........... getFocusedUiControl()
    //   whether that field is OPEN ..... getActivatedUiControl()
    //   what the field's choices are ... props.data
    //
    // The interaction rules below are the aircraft's own source, read off the live instrument
    // with Function.prototype.toString and confirmed one keystroke at a time on the display.
    //
    //   UPPER_PUSH ................ toggles the cursor
    //   cursor OFF + any knob ..... opens the PAGE SELECTOR (upper turns the page,
    //                               lower turns the page GROUP)
    //   cursor ON,  LOWER ......... moves BETWEEN fields
    //   cursor ON,  UPPER ......... acts ON the focused field: opens its list of choices,
    //                               or cycles the character of a text field
    //   in a list,  LOWER ......... moves the highlight; ENT accepts, CLR cancels
    //   in a text field, UPPER .... cycles the character, LOWER moves along the field
    //
    // The FIRST turn of the upper knob on a text field only ACTIVATES it and changes nothing,
    // which is the aeroplane behaving correctly rather than a dropped keystroke.
    //
    // Two control frameworks live in this instrument and they are not interchangeable
    // (DA40G-5). The setup pages, the dialogs and Direct-To use the older one
    // (`scrollController` with a flat `controls` array). The flight plan page and every LIST
    // use the newer `G1000UiControl` (`registeredControls`, `focusedIndex`,
    // `getSelectedIndex`), so the flight plan page's scrollController is EMPTY. The CURSOR
    // flag stays on the scroll controller for both, so ask that and never the control count.
    // The one exception is Airport Information, whose cursor is its current sub-page's focus
    // (A.M.cursor).
    A.M = {};

    A.M.el = function () {
        return document.querySelector("wtg1000-mfd") || document.querySelector("wtg1000-pfd");
    };

    A.M.vs = function () {
        var e = A.M.el();
        return (e && e.viewService) ? e.viewService : null;
    };

    /// Subjects and plain values look the same from here; this reads either.
    A.M.get = function (sub) {
        try { return (sub && typeof sub.get === "function") ? sub.get() : sub; }
        catch (e) { return null; }
    };

    A.M.view = function () { var v = A.M.vs(); return v ? A.M.get(v.activeView) : null; };
    A.M.viewKey = function () { var v = A.M.vs(); return v ? (A.M.get(v.activeViewKey) || "") : ""; };
    A.M.pageKey = function () { var v = A.M.vs(); return v ? (A.M.get(v.openPageKey) || "") : ""; };

    /// The cursor, from the instrument rather than from a colour. Null means the model
    /// could not be reached at all, which is a different answer from "off".
    A.M.cursor = function () {
        var view = A.M.view();
        if (!view || !view.scrollController) return null;
        try {
            if (view.scrollController.getIsScrollEnabled()) return true;

            // ⚠️ Airport Information keeps its cursor on a sub-page. Its own processHEvent
            // answers UPPER_PUSH by focusing or blurring `currentPage` (Info, DP, STAR, APR or
            // WX) and never enables the view's scroll controller. It is the only view on the
            // 2024 MFD with a currentPage.
            var sub = A.M.get(view.currentPage);
            return !!(sub && sub.isFocused === true);
        } catch (e) { return null; }
    };

    A.M.isGroup = function (c) { return !!(c && c.scrollController); };

    /// What KIND of thing a control is, which decides what a keystroke will do to it.
    A.M.kindOf = function (c) {
        if (!c) return "";
        // A waypoint entry box is a group wrapping a text input; it is a LEAF here,
        // because descending into it would lose the fact that it can be typed into.
        if (c.inputComponentRef) return "waypoint";
        // ⚠️ A NUMBER field (the Aux page's Time Offset, Minimum Length) is a group wrapping a
        // newer-framework digit input, and its inner scroll controller is EMPTY - the digits
        // register on the other framework. Treating it as a group would drop it entirely.
        if (c.control && c.control.digitValues !== undefined) return "number";
        // An ACTION BUTTON carries its own caption in props.text and has nothing else -
        // "Sign In", "Check Subscription", "Activate?", "Hold?". Without this the label
        // heuristic would climb out of the button into the box around it.
        //
        // ⚠️ The caption is sometimes a SUBJECT rather than a string, because it CHANGES -
        // Navigraph's button reads "Sign In" or "Sign Out" depending on who is logged in - so
        // a typeof "string" test is not enough.
        if (A.M.captionOf(c)) return "button";
        if (c.MenuItems !== undefined) return "select";
        if (typeof c.getText === "function" && c.dataEntry) return "input";
        if (A.M.isGroup(c)) return "group";
        return "field";
    };

    /// A button's caption, whether it is a fixed string or a Subject that changes.
    A.M.captionOf = function (c) {
        try {
            var t = c.props && c.props.text;
            if (t === undefined || t === null) return "";
            var v = (typeof t.get === "function") ? t.get() : t;
            return (typeof v === "string" && v.length > 0) ? v : "";
        } catch (e) { return ""; }
    };

    A.M.valueOf = function (c) {
        try {
            // A button IS its caption; there is no label-and-value to separate.
            var caption = A.M.captionOf(c);
            if (caption) return caption;
            if (c.inputComponentRef && c.inputComponentRef.instance) {
                return c.inputComponentRef.instance.getText();
            }
            // A number field draws its value TWICE - once for the resting display and once
            // for the digit-by-digit editor - and both nodes stay in the DOM, so reading
            // the wrapper gives "03000 FT 3000 FT". Which one is live depends on whether
            // the field is being edited.
            if (c.control && c.control.digitValues !== undefined) {
                var editing = false;
                try { editing = !!A.M.get(c.control.isEditing); } catch (e3) { }
                var order = editing
                    ? [c.control.activeRef, c.control.inactiveRef]
                    : [c.control.inactiveRef, c.control.activeRef];
                for (var r = 0; r < order.length; r++) {
                    var inst = order[r] && order[r].instance;
                    var v = inst ? text(inst) : "";
                    if (v) return v;
                }
                if (c.control.rootRef && c.control.rootRef.instance) {
                    return text(c.control.rootRef.instance);
                }
            }
            if (typeof c.getText === "function") return c.getText();
            var hl = c.getHighlightElement ? c.getHighlightElement() : null;
            if (hl) return text(hl);
        } catch (e) { }
        return "";
    };

    /// One digit of a number is not a number (DA40G-33). The hold dialog's leg time "1:00" is
    /// three controls, one per digit, drawn as sibling cells with the colon a cell of its own.
    /// A cell whose row is single characters spelling a number reads as the whole number and
    /// the place the cursor is on: "1:00, minutes". Returns null for anything else.
    A.M.digitOf = function (c) {
        var host = A.M.hostOf(c);
        if (!host) return null;
        var cell = host;
        for (var up = 0; up < 2 && cell && cell.parentElement; up++) {
            var row = cell.parentElement;
            var kids = row.children;
            if (kids && kids.length >= 3) {
                var whole = "", digits = [], ok = true;
                for (var i = 0; i < kids.length; i++) {
                    var ch = text(kids[i]).replace(/\s+/g, "");
                    if (!/^[0-9:.]$/.test(ch)) { ok = false; break; }
                    whole += ch;
                    if (/\d/.test(ch)) digits.push(kids[i]);
                }
                if (ok && /^\d+[:.]\d+$/.test(whole)) {
                    var at = digits.indexOf(cell);
                    if (at < 0) return null;
                    var place = "digit " + (at + 1) + " of " + digits.length;
                    var colon = whole.indexOf(":");
                    if (colon >= 0) {
                        var before = colon, after = whole.length - colon - 1;
                        if (at < before) place = "minutes";
                        else if (after === 2) place = (at === before) ? "tens of seconds" : "seconds";
                    }
                    return { whole: whole, place: place };
                }
            }
            cell = row;
        }
        return null;
    };

    /// The DOM node a control actually draws itself into. There are three shapes of it: the
    /// two number fields on the Aux page have neither a containerRef nor a highlight element,
    /// and their markup hangs off the digit input in the OTHER framework.
    A.M.hostOf = function (c) {
        try {
            if (c.containerRef && c.containerRef.instance) return c.containerRef.instance;
            if (c.control && c.control.rootRef && c.control.rootRef.instance) {
                return c.control.rootRef.instance;
            }
            if (c.getHighlightElement) {
                var h = c.getHighlightElement();
                if (h) return h;
            }
        } catch (e) { }
        return null;
    };

    /// The label is whatever the row says once the VALUE is taken off the end of it -
    /// "Time FormatUTC" minus "UTC". The climb is capped and a suspiciously long answer is
    /// thrown away, because the ancestor chain ends at the whole page.
    A.M.labelOf = function (c, value) {
        var host = A.M.hostOf(c);
        if (!host) return "";

        // What to take off the row. Usually just the value, but a NUMBER field renders
        // itself TWICE - "03000FT" for the digit editor and "3000FT" for the resting
        // display, both left in the DOM - so both come off.
        var strip = [];
        if (value) strip.push(value);
        try {
            if (c.control && c.control.digitValues !== undefined) {
                var refs = [c.control.activeRef, c.control.inactiveRef];
                for (var r = 0; r < refs.length; r++) {
                    var t2 = (refs[r] && refs[r].instance) ? text(refs[r].instance) : "";
                    if (t2 && strip.indexOf(t2) < 0) strip.push(t2);
                }
            }
        } catch (e) { }

        // Longest first, or stripping "3000FT" out of "03000FT" leaves a stray zero.
        strip.sort(function (a, b) { return b.length - a.length; });

        // ⚠️ A two-column dialog keeps the label in the value's left-hand sibling. Set Runway
        // draws "Airport | VCBI" and "Runway | 22" as -left/-right divs in one container, so the
        // climb below would reach the container and weld all of it ("AirportVCBIRunway: 22").
        // The left cell beside the value's own cell is the label, and only that.
        var cell = host;
        for (var up = 0; up < 3 && cell; up++) {
            var left = cell.previousElementSibling;
            if (left && hasClassContaining(left, "-left") && !left.querySelector(".highlight-select")) {
                var lt = spacedText(left);
                if (lt && lt.length <= 48 && /[A-Za-z]/.test(lt)) return lt;
            }
            cell = cell.parentElement;
        }

        // ⚠️ A CLIMB THAT REACHES THE FIELD'S OWN -label HAS LEFT ITS ROW. Select Departure and
        // Select Arrival draw "Departure", its selector, "Runway", its selector, "Transition",
        // its selector as siblings of one container (PFD.js slctproc-*). Stripping one value from
        // that container left the others' labels and values: every field read "Departure Runway
        // Transition: NONE" at ESGT (2026-10-27), and the runway "ArrivalARQU1LRunway
        // TransitionARQUS: 03" at ESGG (2026-10-30). A text test cannot catch it (the welded
        // text has no spaces to find the label by), so the test is structural: once the climb
        // holds the label element, that label is the name.
        var ownLabel = A.M.siblingLabelOf(host, true);
        var e2 = host.parentElement;
        for (var d = 0; d < 6 && e2; d++) {
            if (ownLabel && e2.contains(ownLabel)) return spacedText(ownLabel);
            // ⚠️ A label lives in the field's own row, never above the list the row is in.
            // A page menu's rows are self-describing ("Engine Damage: ON") and have no label
            // node at all, so a climb past the list would name every row after the menu's
            // first. Reaching a list container means the row has no label of its own.
            if (hasClassContaining(e2, "-list") || hasClassContaining(e2, "listcontainer")) return "";
            var whole = A.M.ctext(e2);
            var cut = whole;
            for (var i = 0; i < strip.length; i++) cut = cut.split(strip[i]).join(" ");
            cut = cut.replace(/\s+/g, " ").trim();
            // A field that is EMPTY draws placeholder dashes, and those are not part of
            // its name: "Time Offset --:--" is the row, "Time Offset" is the label.
            cut = cut.replace(/[^A-Za-z0-9)]+$/, "").trim();

            // The row has to say MORE than the value, or this is the value's own node and
            // the label lives further up. A label has words, no percent sign and no long runs
            // of digits; without those tests the climb walks past the row into the whole panel
            // and calls the OTHER fields' values a label (the PFD backlight window:
            // "Auto100.00%Auto100.00: PFD Display").
            // ⚠️ A neighbour's empty value is not a name, and neither is a unit (DA40G-33). The
            // approach page's Minimums box is a BARO toggle beside an empty altitude, drawn
            // "_ _ _ _ _FT". Placeholder glyphs mean the climb reached
            // another field, so it is no label and the climb goes on (every level above carries
            // the same glyphs, so it never lands on one; the Aux page's Time Offset, whose own
            // empty rendering is "--:--", still climbs to its name). A bare unit is the field's
            // own unit (A.M.walk puts it back on the value), never its name.
            if (/_|[–—]{2,}|-{2,}/.test(cut)) { e2 = e2.parentElement; continue; }
            if (/^(FT|M|NM|KT|MIN|IN|HPA|MB)$/i.test(cut)) return "@unit:" + cut;
            var looksLikeValues = cut.indexOf("%") >= 0 || /\d{2,}/.test(cut);
            if (cut.length > 0 && cut.length <= 48 && cut !== whole &&
                /[A-Za-z]/.test(cut) && !looksLikeValues) {
                return cut;
            }
            if (!strip.length && whole.length > 0 && whole.length <= 48) return whole;
            e2 = e2.parentElement;
        }
        return A.M.siblingLabelOf(host);
    };

    /// A label-then-control row keeps the label in an earlier sibling. Select Approach draws
    /// "APR", its selector, "TRANS", its selector, "MINS", the toggle and the value as siblings
    /// of one container, each label classed -label (PFD.js slct-appr-*), so labelOf's climb
    /// finds no name. The nearest -label before the field's cell names it, which also gives the
    /// minimums value, after its toggle, the MINS label. The departure and arrival dialogs pair
    /// the same way (A.procChoiceLines), and labelOf's climb stops at the label.
    /// <paramref name="asElement"/> answers the label element (or null) instead of its text.
    A.M.siblingLabelOf = function (host, asElement) {
        // Six levels, not three: the minimums value is a digit editor nested inside its
        // -value cell, and three levels do not reach the cell. A box or a list is the edge of
        // the field's own row, so the search stops there.
        var cell = host;
        for (var up = 0; up < 6 && cell && cell.nodeType === 1; up++) {
            if (hasClassContaining(cell, "groupbox") || hasClassContaining(cell, "-list")) break;
            for (var sib = cell.previousElementSibling; sib; sib = sib.previousElementSibling) {
                if (sib.tagName === "HR") break;
                if (!hasClassContaining(sib, "-label") || !visible(sib)) continue;
                if (sib.querySelector(".highlight-select")) break;
                var st = spacedText(sib);
                if (st && st.length <= 48 && /[A-Za-z]/.test(st)) return asElement ? sib : st;
                break;
            }
            cell = cell.parentElement;
        }
        return asElement ? null : "";
    };

    /// The BOX a field lives in - "Date / Time", "Display Units", "Nearest Airport".
    ///
    /// "Minimum Length" means very little until you know it is the NEAREST AIRPORT box
    /// (DA40G-17).
    ///
    /// `groupbox` + `groupbox-title` is the instrument's own pairing and is used on every
    /// page family - the setup pages, Direct-To, the page menus, the procedure pages - so
    /// this is one rule rather than a per-page table.
    A.M.groupOf = function (c, label) {
        var host = A.M.hostOf(c);

        // FIRST PASS: the real box. The setup pages, Direct-To, the page menus and the
        // procedure pages all use groupbox + groupbox-title, and that pairing is exact.
        var e = host;
        for (var d = 0; d < 8 && e; d++) {
            if (hasClassContaining(e, "groupbox")) {
                var boxed = e.querySelector(".groupbox-title");
                if (boxed) {
                    var bv = A.M.ctext(boxed);
                    if (bv && bv.length <= 40) return bv;
                }
            }
            e = e.parentElement;
        }

        // SECOND PASS, and ONLY when there was no box at all. The PFD's own windows name
        // their rows with their own classes - "timerref-timer-title", "timerref-mins-title".
        //
        // ⚠️ It must not run when a box exists. The setup page's ROWS also carry a title
        // element, so this pass would answer "Time Format, Time Format: UTC" there. Anything
        // matching the label is rejected for the same reason.
        e = host;
        for (var d2 = 0; d2 < 8 && e; d2++) {
            var titled = e.querySelector("[class*=title]");
            if (titled && titled !== host && !titled.contains(host)) {
                var tv = A.M.ctext(titled);
                if (tv && tv.length <= 40 && tv !== label) return tv;
            }
            e = e.parentElement;
        }

        return "";
    };

    /// Every field on the page, in the order the knob walks them.
    ///
    /// ⚠️ The text of an ancestor is read once per walk. labelOf and groupOf climb up to
    /// eight ancestors per field and read each one's whole text, and on a long list those
    /// ancestors are the SAME list containers for every row: uncached, the Flight Plan
    /// Catalog's 99 slots read the whole catalog about six hundred times and one scrape takes
    /// 2.1 s (measured live). The cache lives for one walk only, so nothing is ever stale.
    A.M.fields = function (of) {
        var view = of || A.M.view();
        var out = [];
        if (!view || !view.scrollController) return out;
        A.M._tc = (typeof Map === "function") ? new Map() : null;
        try {
            A.M.walk(view.scrollController, "", out, 0, null);
            A.M.nameByRow(out, /MenuDialog$/.test(A.M.viewKey() || ""));
            // A field named the same as its box says the name once: the procedure pages' boxes
            // are "Departure", "Runway", "Transition" and so are their fields.
            // A box that names its fields says the last one too: the hold dialog's box is
            // "Direction, Course" over "Course: 000°".
            for (var dn = 0; dn < out.length; dn++) {
                var lb = out[dn].label, gp = out[dn].group || "";
                if (lb && (lb === gp || gp.split(/,\s*/).pop() === lb)) out[dn].label = "";
            }
        } finally {
            A.M._tc = null;
        }
        return out;
    };

    /// text(), remembered for the duration of one walk (see A.M.fields).
    A.M.ctext = function (el) {
        var tc = A.M._tc;
        if (!tc || !el) return text(el);
        var v = tc.get(el);
        if (v === undefined) { v = text(el); tc.set(el, v); }
        return v;
    };

    /// An empty slot of a list: its number, if any, and nothing but placeholder underscores.
    A.M.isEmptySlot = function (value) {
        var v = String(value || "").replace(/^\s*\d+\s*,?\s*/, "");
        return /_/.test(v) && /^[_\s\/]+$/.test(v);
    };

    // Names fields by the row they share.
    //
    // The PFD's nearest-airport window needs it: its fifty fields all report the groupbox
    // title "RWY", and their own labels are empty, so nothing says which airport a frequency
    // belongs to.
    //
    // The instrument pairs them itself: the control paths run 0.0.0 / 0.0.1, 0.1.0 / 0.1.1 -
    // <list>.<row>.<field> - so an airport and its frequency are the two controls of ONE row.
    // Ask the path, do not pattern-match the value: an ident and a frequency are only
    // sometimes distinguishable by shape.
    //
    // Two rules, both structural:
    //   - a group title shared by EVERY field discriminates nothing (the window is already
    //     announced by name), so it is dropped. One that varies is kept - it is what makes
    //     "Nearest Airport, Minimum Length" read correctly on the setup page.
    //   - a field that is not the FIRST of its row is labelled with the first one's value,
    //     so the frequency is announced as the airport's.
    A.M.nameByRow = function (fields, isMenu) {
        if (!fields || !fields.length) return;

        // Drop a group that is the same on every field.
        var g0 = fields[0].group || "", uniform = true;
        for (var i = 1; i < fields.length; i++) {
            if ((fields[i].group || "") !== g0) { uniform = false; break; }
        }
        if (uniform && g0) {
            for (var j = 0; j < fields.length; j++) fields[j].group = "";
        }

        // ⚠️ A menu is a list of entries, never a row with a subject (DA40G-16). Every page
        // menu nests its entries under one list, so they share a row path, and naming them
        // after the first entry would say the first entry again before every other.
        if (isMenu) return;

        // Label the rest of a row with the row's first value.
        var rowOf = function (p) {
            var t = String(p || "");
            var k = t.lastIndexOf(".");
            return k < 0 ? "" : t.substring(0, k);
        };

        // A top-level field has no row: Aux System Setup's fourteen controls sit flat at paths
        // "0".."13" with no dot at all, so rowOf() gives "" and every one of them is skipped
        // here. Row naming applies only where the instrument actually nested the controls.
        //
        // ⚠️ Three things cannot name a row. The hold dialog has the first two: its leg row
        // draws EITHER a distance or a time, and keeps both in the DOM, so the hidden "4.0 NM"
        // pair registers as the row's FIRST control and the visible time digits follow it.
        //
        //   - A field that is NOT SELECTABLE is not the row's subject. The knob cannot
        //     reach it, and here it is the branch the page is not drawing.
        //   - A value with NO LETTER IN IT cannot be a name. "4.0" and "1" describe the
        //     thing they sit in; only a word can say what the thing IS.
        //   - A value that already names itself ("Engine Damage: ON") is a whole menu ENTRY
        //     (DA40G-16). It neither names a row nor takes a row's name.
        //
        // A row with no name leaves its later fields unlabelled, which reads as the bare
        // value: better than a confident wrong one.
        var selfNamed = function (f) {
            return /^[^:]*[A-Za-z][^:]*:\s+\S/.test(String((f && f.value) || ""));
        };
        var canName = function (f) {
            if (!f || f.able === false) return false;
            if (selfNamed(f)) return false;
            return /[A-Za-z]/.test(String(f.value || ""));
        };

        var firstOfRow = {}, groupOfRow = {};
        for (var m = 0; m < fields.length; m++) {
            // A list entry is a whole item of its own, never a row's subject or its field.
            if (fields[m].entry) continue;
            var r = rowOf(fields[m].p);
            if (!r) continue;
            if (!(r in firstOfRow)) {
                firstOfRow[r] = canName(fields[m]) ? fields[m].value : "";
                groupOfRow[r] = fields[m].group || "";
                continue;
            }
            // Not the first of its row, and carrying no label of its own.
            // A BUTTON is never named after its row: the procedure page's Load button sits in
            // the airport's row. Nor is a field in a box of its own (DA40G-33): the procedure
            // page's Minimums sit in the airport's row too. A field with no box, or the row's
            // own box, is still named after it.
            var ownBox = fields[m].group || "";
            if (!fields[m].label && firstOfRow[r] && !selfNamed(fields[m]) &&
                fields[m].kind !== "button" && (ownBox === "" || ownBox === groupOfRow[r])) {
                fields[m].label = firstOfRow[r];
            }
        }
    };

    A.M.walk = function (sc, prefix, out, depth, list) {
        var n = 0;
        try { n = sc.getControlsCount(); } catch (e) { return; }

        for (var i = 0; i < n; i++) {
            var c = sc.controls[i];
            var path = prefix + (prefix ? "." : "") + i;
            var kind = A.M.kindOf(c);

            if (kind === "group" && depth < 4) {
                var inner = 0;
                try { inner = c.scrollController.getControlsCount(); } catch (e) { }
                // An EMPTY group with nothing in the other framework either is a
                // placeholder the page never filled in; reporting "blank field" four times
                // running is noise, so it is dropped.
                // A LIST's direct children are its ENTRIES (see below); everything else
                // walks as before.
                var isList = !!(c.constructor && c.constructor.name === "List");
                if (inner > 0) { A.M.walk(c.scrollController, path, out, depth + 1, isList ? { group: null } : null); }
                continue;
            }

            // A list entry is one thing, read field by field, and names nothing. The Flight
            // Plan Catalog's slots are a number span and a name block, so an entry is read
            // through its fields ("1, LOWG/LOWK"), an empty one says so, and none of them
            // climbs for a label: the list's box is looked up once and shared.
            if (list && kind === "field") {
                var ev = A.M.valueOf(c);
                try {
                    var d0 = A.M.hostOf(c);
                    while (d0 && d0.children && d0.children.length === 1) d0 = d0.children[0];
                    var rt = A.M.rowText(d0);
                    if (rt) ev = rt;
                } catch (e6) { }
                var empty = A.M.isEmptySlot(ev);
                if (empty) {
                    var num = /^\s*(\d+)/.exec(ev);
                    ev = (num ? num[1] + ", " : "") + "empty";
                }
                if (list.group === null) list.group = A.M.groupOf(c, "");
                out.push({
                    p: path, kind: kind, group: list.group, label: "", value: ev, ctrl: c,
                    able: !(c.getIsFocusable && !c.getIsFocusable()),
                    focused: !!(c.getIsFocused && c.getIsFocused()),
                    active: !!(c.getIsActivated && c.getIsActivated()),
                    entry: true, empty: empty
                });
                continue;
            }

            var value = A.M.valueOf(c);
            // A field the aeroplane has GREYED OUT is still a field and is never dropped: the
            // Aux page's Time Offset is unavailable precisely because Time Format is UTC.
            //
            // It is spoken as ", dimmed", the app-wide word (the A380 MFD, the A380 MCDU, the
            // flyPad browser view). "not available" is only A.M.goPage's RETURN CODE, which
            // means a page key the display does not know, and the window reads it.
            var able = true;
            try { if (c.getIsFocusable) able = !!c.getIsFocusable(); } catch (e2) { }

            // ⚠️ A waypoint box is open when the input inside it is open, not when the wrapper
            // is: the wrapper says "not editing" while the pilot is typing into it.
            var active = !!(c.getIsActivated && c.getIsActivated());
            if (kind === "waypoint") {
                try { active = !!c.inputComponentRef.instance.getIsActivated(); } catch (e4) { }
            }
            if (kind === "number") {
                try { active = !!A.M.get(c.control.isEditing); } catch (e5) { }
            }

            var digit = kind === "field" ? A.M.digitOf(c) : null;
            if (digit) value = digit.whole + ", " + digit.place;
            var label = kind === "button" ? "" : A.M.labelOf(c, digit ? digit.whole : value);
            // A bare unit is the value's, and the field may still have a -label before it
            // (Select Approach's minimums: "FT" beside the value, "MINS" before it).
            if (label.indexOf("@unit:") === 0) {
                value = value + " " + label.substring(6);
                label = A.M.siblingLabelOf(A.M.hostOf(c));
            }
            // A BUTTON is boxed only by a real groupbox. The second, title-hunting pass would
            // name the Direct-To dialog's "Activate?" after the neighbouring field title, "BRG".
            var group = kind === "button" ? A.M.boxTitleOf(A.M.hostOf(c)) : A.M.groupOf(c, label);
            // A Direct-To box has no label of its own on screen - the pilot is looking at
            // a dialog whose whole subject is the waypoint - so it gets named rather than
            // read out as a bare ident with no idea what it is.
            if (!label && kind === "waypoint") label = "Waypoint";

            out.push({
                p: path,
                kind: kind,
                group: group,
                label: label,
                value: value,
                ctrl: c,
                able: able,
                focused: !!(c.getIsFocused && c.getIsFocused()),
                active: active
            });
        }
    };

    /// The text input the pilot is on, if any. Preferring the ACTIVATED one matters: a
    /// page can hold several boxes and only the open one is being typed into.
    A.M.input = function () {
        var view = A.M.view();
        if (!view) return null;

        var best = null, fallback = null;

        function consider(c) {
            var ic = (c.inputComponentRef && c.inputComponentRef.instance)
                ? c.inputComponentRef.instance
                : ((typeof c.getText === "function" && c.dataEntry) ? c : null);
            if (!ic) return false;
            if (!fallback) fallback = ic;
            try {
                if (ic.getIsActivated() || ic.getIsFocused() ||
                    (c.getIsFocused && c.getIsFocused())) best = ic;
            } catch (e) { }
            return true;
        }

        function scan(sc, depth) {
            var n = 0;
            try { n = sc.getControlsCount(); } catch (e) { return; }
            for (var i = 0; i < n; i++) {
                var c = sc.controls[i];
                if (consider(c)) continue;
                if (c.scrollController && depth < 4) scan(c.scrollController, depth + 1);
            }
        }

        if (view.scrollController) { try { scan(view.scrollController, 0); } catch (e) { } }
        if (best) return best;

        // ⚠️ And now the other framework: never give up on an empty or missing
        // view.scrollController. The FLIGHT PLAN PAGE is built on G1000UiControl and its scroll
        // controller is EMPTY, so without this nothing can be typed into it.
        //
        // Deepest link first: the focus chain ends at the control actually being edited, and a
        // parent group can carry a stale input reference from a sibling field.
        try {
            var roots = A.M.f2Roots(view);
            for (var r = 0; r < roots.length; r++) {
                var chain = A.M.f2Chain(roots[r]);
                for (var k = chain.length - 1; k >= 0; k--) {
                    if (consider(chain[k]) && best) return best;
                }
            }
        } catch (e) { }

        return best || fallback;
    };

    /// Types an ident into the display's own text input (DA40G-8). The G1000 itself offers
    /// keyboard entry into these boxes - the input component carries activateKeyboardInput
    /// and setValueFromOS for exactly that - and every character goes through the same setText
    /// the on-screen keyboard uses, so the database search, the autocomplete and the facility
    /// lookup are the aircraft's own.
    /// <paramref name="into"/> is the input to type into; left out, the one the cursor is on.
    A.M.type = function (str, into) {
        var ic = into || A.M.input();
        if (!ic) return "no text field";

        var s = String(str || "").toUpperCase().replace(/[^A-Z0-9]/g, "");
        if (!s) return "nothing to type";

        try {
            if (!ic.getIsActivated()) ic.activate();
            // Park the edit cursor on the LAST character typed, which is where a pilot who
            // had turned the knob would be, so the next turn continues the ident rather
            // than restarting it.
            ic.setText(s, s.length - 1, true);
            return "ok";
        } catch (e) { return "error " + e; }
    };

    /// ⚠️ The name beside this input, not the first one on the display. A WaypointInput draws
    /// its input, name and city inside one .wpt-entry (PFD.js WaypointInput), and the PFD can
    /// show another .wpt-entry at the same time, whose facility would be read for this one.
    /// The display-wide first match is only the fallback for an input drawn without a
    /// .wpt-entry of its own.
    A.M.entryText = function (ic, sel) {
        var entry = null;
        try {
            var box = ic && ic.textBoxRef && ic.textBoxRef.instance;
            if (box && box.closest) entry = box.closest(".wpt-entry");
        } catch (e) { }
        return text(entry ? entry.querySelector(sel) : firstVisible(sel));
    };

    /// What the aeroplane made of what was typed, after its own debounced database search
    /// has had time to run. The ident that comes back is the AUTOCOMPLETED one, so a pilot
    /// who typed three letters hears the whole ident and the facility it belongs to.
    A.M.typed = function () {
        var ic = A.M.input();
        var bits = [];
        if (ic) { try { bits.push(ic.getRawText()); } catch (e) { } }

        var name = A.M.entryText(ic, ".wpt-entry-name");
        var city = A.M.entryText(ic, ".wpt-entry-location");
        if (name) bits.push(name);
        if (city) bits.push(city);

        if (!bits.length) return "nothing entered";
        if (bits.length === 1) return bits[0] + ", no match";
        return bits.join(", ");
    };

    // ------------------------------------------------------- the OTHER control framework
    //
    // The flight plan page, the checklist and every list are built on `G1000UiControl`,
    // which does not use the scroll controller at all: a control holds its children in
    // `registeredControls`, remembers which of them has focus in `focusedIndex`, and the
    // focused one may itself have children. So "what is the cursor on" is a WALK, not a
    // lookup.
    //
    // Where the text lives differs by control: a checklist item keeps it in `itemRef`, a
    // list in `el`, a number field in `rootRef`. All of them are tried rather than assumed.
    /// What a reference (or a Subject holding one) points at, or null. ⚠️ Reading `.instance` on
    /// an EMPTY reference throws "Instance was null" on this G1000 (measured).
    A.M.inst = function (r) {
        try {
            var v = A.M.get(r);
            if (v && v.instance !== undefined) v = v.instance;
            return (v && typeof v === "object") ? v : null;
        } catch (e) { return null; }
    };

    A.M.f2Roots = function (view) {
        var roots = [];
        if (!view) return roots;

        // ⚠️ The live flight plan, never the first copy. The Navigraph plugin replaces the flight
        // plan page with one that keeps a narrow and a wide plan, and names the live one here.
        var live = A.M.inst(view.activeFplRef);
        if (live && live._UICONTROL_ !== undefined) return [live];

        var names = Object.getOwnPropertyNames(view);
        for (var i = 0; i < names.length; i++) {
            var v;
            try { v = view[names[i]]; } catch (e) { continue; }
            if (!v || typeof v !== "object") continue;

            // A page keeps the same control under several names; each is one root.
            var inst = v._UICONTROL_ !== undefined ? v : A.M.inst(v);
            if (inst && inst._UICONTROL_ !== undefined && roots.indexOf(inst) < 0) roots.push(inst);
        }
        return roots;
    };

    /// The focus chain from a root DOWNWARDS, deepest last.
    ///
    /// It is the chain and not just the last link, because the deepest control does not
    /// always carry the readable element: the nearest-airport page focuses a group whose
    /// innermost child renders nothing of its own. The deepest link that HAS text is the
    /// answer.
    A.M.f2Chain = function (root) {
        var chain = [], d = root, guard = 0;
        while (d && guard++ < 10) {
            chain.push(d);
            if (!(d.length > 0)) break;

            var i = -1;
            try { i = d.getFocusedIndex(); } catch (e) { break; }
            if (i < 0) break;

            var c = null;
            try { c = d.getChild(i); } catch (e) { break; }
            if (!c) break;
            d = c;
        }
        return chain;
    };

    A.M.f2Element = function (c) {
        // ⚠️ A list is not one thing. Asking a list for its element hands back every row it
        // holds, welded together. A list knows which row is selected; ask it.
        try {
            if (typeof c.getSelectedElement === "function") {
                var sel = c.getSelectedElement();
                if (sel && sel.nodeType === 1) return sel;
            }
        } catch (e) { }

        // `frequencyEl`: the Nearest VOR page's frequency box, a control that keeps its one
        // readable node under that name. `nameEl`: the runway box's RunwaySelector (Airport
        // Information, and Nearest Airports' RNWY).
        var names = ["itemRef", "el", "rootRef", "activeRef", "containerRef", "frequencyEl", "nameEl"];
        for (var i = 0; i < names.length; i++) {
            try {
                var v = c[names[i]];
                var inst = (v && v.instance) ? v.instance : v;
                if (inst && inst.nodeType === 1) return inst;
            } catch (e) { }
        }
        try {
            if (c.props && c.props.ref && c.props.ref.instance && c.props.ref.instance.nodeType === 1)
                return c.props.ref.instance;
        }
        catch (e) { }
        try {
            if (c.getHighlightElement) {
                var h = c.getHighlightElement();
                if (h && h.nodeType === 1) return h;
            }
        } catch (e) { }
        return null;
    };

    /// The runway box under the cursor: the runway the knob cycles, then the rest of its box,
    /// "Runway 03L-21R, HARD SURFACE, 3753 FT x 144 FT". "" for any element that is not the
    /// runway selector's name.
    A.M.runwayLine = function (el) {
        if (!el || el.nodeType !== 1 || !hasClassContaining(el, "runways-name")) return "";
        var parts = ["Runway " + spacedText(el)];
        var box = el.closest ? el.closest(".mfd-nearest-airport-runways") : null;
        var kids = box ? box.children : [];
        for (var i = 0; i < kids.length; i++) {
            if (kids[i].contains(el)) continue;
            var t = spacedText(kids[i]);
            if (t) parts.push(t);
        }
        return parts.join(", ");
    };

    /// The column a cursor stop inside a list row sits in, named by the list's own header:
    /// a cell classed `<key>-value` (or `mfd-<key>-value`) sits under the header element whose
    /// id is `<key>`, the pairing the flight plan draws ("DTK", "DIS", "ALT" over
    /// dtk-value, dis-value, alt-value). Null for a stop in no such cell, or with no header
    /// to name it, so the row is read as before.
    A.M.columnOf = function (el, row) {
        for (var e = el; e && e.nodeType === 1 && e !== row; e = e.parentElement) {
            var tokens = classList(e);
            for (var t = 0; t < tokens.length; t++) {
                var m = /^(?:[a-z]+-)?([a-z]+)-value$/.exec(tokens[t]);
                if (!m) continue;
                for (var box = row.parentElement; box && box.nodeType === 1; box = box.parentElement) {
                    var head = box.querySelector("#" + m[1]);
                    if (head && !row.contains(head)) {
                        var name = text(head);
                        return name ? { name: name, cell: e } : null;
                    }
                }
            }
        }
        return null;
    };

    /// Which digit an altitude being edited in a list cell is on, ", digit 4 of 5", or "" when
    /// the cell is not being edited. The flight plan's ALT editor draws one span per digit and
    /// marks the live one, the one the knob would change, highlight-select. Same words as
    /// A.M.digitOf.
    A.M.editPlaceOf = function (cell) {
        var spans = cell.querySelectorAll("span");
        var digits = [], at = -1;
        for (var i = 0; i < spans.length; i++) {
            if (spans[i].children.length || !/^\d$/.test(text(spans[i]).replace(/\s+/g, ""))) continue;
            if (classList(spans[i]).indexOf("highlight-select") >= 0) at = digits.length;
            digits.push(spans[i]);
        }
        return at < 0 ? "" : ", digit " + (at + 1) + " of " + digits.length;
    };

    /// The title of the box an element is drawn in ("Frequency"), from the instrument's own
    /// groupbox + groupbox-title pairing, or "" when it sits in none.
    A.M.boxTitleOf = function (el) {
        var e = el;
        for (var d = 0; d < 6 && e && e.nodeType === 1; d++) {
            if (hasClassContaining(e, "groupbox")) {
                var t = text(e.querySelector(".groupbox-title"));
                if (t && t.length <= 40) return t;
            }
            e = e.parentElement;
        }
        return "";
    };

    /// A list row is read field by field, never through the text joiner (DA40G-12). The last
    /// digit of an identifier and the first of a bearing are both digits, so any rule that
    /// keeps a clock from becoming "0 : 0 0" welds "VCBI 020" into one token. Its own child
    /// elements ARE the fields: "VCBI, 250°, 0.1 NM".
    A.M.rowText = function (el2) {
        // ⚠️ Only a DOM element. A caller can hand in a component object whose `children` is
        // not a NodeList (the checklist page's GROUP and CHECKLIST selectors), and text() on
        // one THROWS inside createTreeWalker.
        if (!el2 || el2.nodeType !== 1) return "";

        // A flight plan leg is read the way the page reads it, by the same reader as
        // flightPlanRows: text() welds the leg's cells together.
        var leg = el2.closest ? el2.closest(".fix-container") : null;
        if (leg) {
            // ⚠️ A leg has two cursor stops, the waypoint and its altitude. The second one says
            // which column it is on, or every waypoint would sound listed twice.
            var col = A.M.columnOf(el2, leg);
            if (col) {
                var ident = spacedText(leg.querySelector(".fix-name"));
                return (ident ? ident + " " : "") + col.name + ": " + (spacedText(col.cell) || "blank") +
                    A.M.editPlaceOf(col.cell);
            }
            var legLine = A.fieldsOf(leg);
            if (legLine && legLine.replace(/blank|[\s,_]/g, "")) return legLine;
        }

        // The blank row at the end of a segment. With the cursor there the focused element is
        // the whole SEGMENT. What the screen shows under the cursor is the segment's dashed
        // row, so that is what is said.
        var hdr = el2.querySelector ? el2.querySelector(".header-name") : null;
        if (hdr && el2.querySelector(".fix-container")) {
            var segName = spacedText(hdr);
            if (segName) return segName + ", blank row";
        }

        var kids = el2.children;
        if (kids && kids.length > 1) {
            var parts = [];
            for (var i = 0; i < kids.length; i++) {
                if (!kids[i] || kids[i].nodeType !== 1) continue;
                var v = text(kids[i]);
                if (v) parts.push(v);
            }
            if (parts.length) return parts.join(", ");
        }
        return text(el2);
    };

    // ------------------------------------------------------------- the DISPLAY UNITS
    //
    // The pilot sets these on the MFD's Aux System Setup page — NAV angle, distance and
    // speed, altitude and vertical speed, temperature, weight, fuel — and MSFSBA's own DA40
    // readouts follow them.
    //
    // Where they live: not in a SimVar and not in an L:var. They are Working Title user
    // settings, held by the instrument's `settingSaveManager` and persisted into the
    // aeroplane's own profile (`DA40.profile_1`). Nothing outside the instrument can read
    // them, which is why they reach MSFSBA down this socket and no other way.
    //
    // Both displays carry the same six, verified live — the settings are shared over the
    // instrument bus. That matters: the CAS monitor holds an always-on socket to the PFD, so
    // the units arrive whether or not a display window is open.
    A.M.UNIT_KEYS = [
        ["unitsNavAngle", "bearings"],
        ["unitsDistance", "distance"],
        ["unitsAltitude", "altitude"],
        ["unitsTemperature", "temperature"],
        ["unitsWeight", "weight"],
        ["unitsFuel", "fuel"],

        // The barometric unit is a separate setting and it is not in the units box on the
        // setup page - it lives on the PFD, under PFD Opt, ALT Units. It is a boolean rather
        // than a name, so it is turned into one here.
        ["baroHpa", "pressure"]
    ];

    A.M.units = function () {
        var el = A.M.el();
        var mgr = el && el.settingSaveManager;
        if (!mgr) return [];

        var found = {};
        try {
            var entries = mgr.entries;
            for (var i = 0; i < entries.length; i++) {
                var s = entries[i], name = null, value = null;
                try {
                    var setting = s.setting || s;
                    name = setting.definition ? setting.definition.name : setting.name;
                    value = setting.value;
                } catch (e) { continue; }
                if (name) found[name] = value;
            }
        } catch (e) { return []; }

        var out = [];
        for (var k = 0; k < A.M.UNIT_KEYS.length; k++) {
            var key = A.M.UNIT_KEYS[k][0];
            if (found[key] === undefined || found[key] === null) continue;

            var value = found[key];
            if (key === "baroHpa") value = value ? "hectopascals" : "inches";
            out.push(A.M.UNIT_KEYS[k][1] + " " + String(value));
        }
        return out;
    };

    /// The units as ONE row, readable aloud and parseable by the app.
    ///
    /// ⚠️ THE WORDING IS A CONTRACT with CowsDA40Definition.Units.cs, which reads this row
    /// off the same scrape the CAS monitor already runs and converts every DA40 readout
    /// into it. "Display units: " and the "<dimension> <value>" pairs are what it matches.
    A.pushUnits = function (rows) {
        var u = [];
        try { u = A.M.units(); } catch (e) { u = []; }
        if (u.length) rows.push("Display units: " + u.join(", "));
    };

    // ------------------------------------------------------------------- the page map
    //
    // The page selector's own table gives every page a KEY, and a page with an EMPTY key has
    // no view behind it at all - it is a label the stock Working Title G1000 draws for a page
    // it has never implemented (DA40G-6). Seven of the nine Aux pages are like that: Trip
    // Planning, Utility, GPS Status, XM Radio, System Status, Connext Setup and Databases. So
    // are Weather Data Link, TAWS-B, VRP Information, User WPT Information, and four of the
    // eight Nearest pages.
    //
    // The table lives on the page-selector view, so it is read once, on demand, by opening
    // the selector and closing it again, and then cached for the session.
    /// The PFD has no PAGES at all - it has WINDOWS, and several of them (the timer, the
    /// ADF/DME tuner, the nearest-airport list, the alert list, the display backlighting)
    /// have no bezel button and live behind softkeys a pilot has to find first. They are
    /// all registered views, so the same list serves them, and the same open call reaches
    /// them. These names are the Garmin ones, because the view keys are not English.
    ///
    /// ⚠️ Only what a key or softkey on the PFD opens. This list is a shortcut to the PFD's
    /// own buttons, so it offers nothing the real G1000 does not let a pilot open directly.
    /// Set Runway, the Select dialogs, Hold At, Select Airway and Waypoint Information are
    /// opened only from inside another window (Set Runway opened directly comes up with no
    /// airport). They stay in A.M.DIALOGS, which names them and opens nothing.
    A.M.PFD_WINDOWS = [
        ["Nearest", "Nearest Airports"],
        ["TimerRef", "Timer and References"],
        ["ADFDME", "ADF and DME Tuning"],
        ["Alerts", "Alerts"],
        ["PFDSetup", "PFD Setup and Backlighting"],
        ["DirectTo", "Direct To"],
        ["FPL", "Active Flight Plan"],
        ["PROC", "Procedures"]
    ];

    /// Dialogs another window opens, for their names only. Never offered to open.
    A.M.DIALOGS = [
        ["WptInfo", "Waypoint Information"],
        ["SetRunway", "Select Runway"],
        ["SelectDeparture", "Select Departure"],
        ["SelectArrival", "Select Arrival"],
        ["SelectApproach", "Select Approach"],
        ["SelectAirway", "Select Airway"],
        ["HoldAt", "Hold At"]
    ];

    /// The MFD's own windows that the PFD table does not name.
    A.M.MFD_WINDOWS = [
        ["WptDup", "Duplicate Waypoints"],
        ["MapSettings", "Map Settings"],
        ["FlightPlanCatalog", "Flight Plan Catalog"]
    ];

    /// The name of a window open over an MFD page, not the page's. The bar at the top of the
    /// screen keeps the page's title under a window, and Direct-To draws no title of its own.
    /// "" for a page, for the PFD (its windows are its pages), and for a window named another
    /// way: a question dialog, the page selector, a page menu.
    A.M.windowName = function (key) {
        if (!key || A.side() === "PFD" || key === A.M.pageKey()) return "";
        var lists = [A.M.PFD_WINDOWS, A.M.DIALOGS, A.M.MFD_WINDOWS];
        for (var l = 0; l < lists.length; l++) {
            for (var i = 0; i < lists[l].length; i++) {
                if (lists[l][i][0] === key) return lists[l][i][1];
            }
        }
        return "";
    };

    A.M.pageMap = function () {
        if (A._pageMap) return A._pageMap;

        var vs = A.M.vs();
        if (!vs) return [];

        if (A.side() === "PFD") {
            var wins = [];
            for (var w = 0; w < A.M.PFD_WINDOWS.length; w++) {
                var key = A.M.PFD_WINDOWS[w][0];
                wins.push({ name: A.M.PFD_WINDOWS[w][1], key: A.M.has(key) ? key : "" });
            }
            A._pageMap = [{ group: "PFD", pages: wins }];
            return A._pageMap;
        }

        var weOpened = false, d = null;
        try {
            if (A.M.viewKey() === "PageSelect") { d = A.M.view(); }
            else { d = vs.open("PageSelect", true); weOpened = true; }

            var tabs = [];
            try {
                for (var i = 0; i < (d.tabRefs || []).length; i++) {
                    tabs.push(text(d.tabRefs[i].instance));
                }
            } catch (e) { }

            var out = [];
            for (var g = 0; g < d.pageGroups.length; g++) {
                var arr = d.pageGroups[g];
                if (arr && arr.getArray) arr = arr.getArray();
                if (arr && arr.get) arr = arr.get();
                var pages = [];
                for (var j = 0; j < arr.length; j++) {
                    var p = arr[j];
                    if (!p || !p.name) continue;
                    pages.push({ name: p.name, key: p.key || "" });
                }
                out.push({ group: tabs[g] || ("Group " + (g + 1)), pages: pages });
            }

            // The EIS tab carries the AIRCRAFT's own pages and is not in that table, so it
            // is added from the registered views.
            // ⚠️ Two spellings (DA40G-27). The NG's plugin registers Da40NgEnginePage and
            // Da40NgChecklistPage; the XLS's registers Da40EnginePage and Da40ChecklistPage.
            var eis = [];
            var engineKey = A.M.has("Da40NgEnginePage") ? "Da40NgEnginePage"
                          : A.M.has("Da40EnginePage") ? "Da40EnginePage" : "";
            var checklistKey = A.M.has("Da40NgChecklistPage") ? "Da40NgChecklistPage"
                             : A.M.has("Da40ChecklistPage") ? "Da40ChecklistPage" : "";
            if (engineKey) eis.push({ name: "Engine", key: engineKey });
            if (checklistKey) eis.push({ name: "Checklist", key: checklistKey });
            if (eis.length) out.push({ group: tabs[out.length] || "EIS", pages: eis });

            A._pageMap = out;
            return out;
        } catch (e) {
            return [];
        } finally {
            try { if (weOpened && d && d.close) d.close(); } catch (e2) { }
        }
    };

    // ⚠️ Never define an A.M function above `A.M = {}`, for example beside A.pageTitle, which
    // uses this one: it throws at LOAD, and a load that throws leaves the PREVIOUS agent
    // resident, so every read still answers and the change appears to do nothing.
    A.M.pageName = function () {
        try {
            var key = String(A.M.pageKey() || "");
            if (!key) return "";
            var map = A.M.pageMap() || [];
            for (var g = 0; g < map.length; g++) {
                var ps = map[g].pages || [];
                for (var p = 0; p < ps.length; p++) {
                    if (ps[p].key === key) return { group: map[g].group, page: ps[p].name };
                }
            }
        } catch (e) { }
        return "";
    };

    A.M.has = function (key) {
        var vs = A.M.vs();
        try { return !!(vs && vs.registeredViews && vs.registeredViews.get(key)); }
        catch (e) { return false; }
    };

    /// The active leg, and the one before it, straight out of the flight plan.
    ///
    /// ⚠️ The stock GPS ident SimVars are empty on every procedure. `GPS WP NEXT ID` and
    /// `GPS WP PREV ID` are written by the G1000's GpsSynchronizer from
    /// `plan.getLeg(plan.activeLateralLeg).name`, off a plan-change event that does not fire
    /// as a procedure sequences: measured live on a hand-built ANUT1D departure, both were
    /// EMPTY STRINGS while the flight plan's own `getLeg(5).name` returned "BI583". Distance
    /// and bearing stay correct, because those ride continuous LNAV events.
    ///
    /// Read from the planner instead. Returns "prev|next|segment", either name possibly empty -
    /// a fix-less path/terminator leg genuinely has no name and must stay empty rather
    /// than be invented. The segment is A.M.segmentName's: all three from one read, so a leg is
    /// never given another leg's segment.
    A.M.activeLeg = function () {
        try {
            var e = A.M.el();
            var p = e && e.planner;
            if (!p || !p.hasActiveFlightPlan()) return "||";

            var fp = p.getActiveFlightPlan();
            var a = fp.activeLateralLeg;
            if (!(a >= 0) || a >= fp.length) return "||";

            // ⚠️ A leg can carry a fix and no name. A Direct-To leg is built by the FMS rather
            // than lifted out of a procedure, so `name` can be empty where an enroute leg's is
            // filled in, and the SimVar can be empty too. The fix is still on the leg as its
            // ICAO.
            //
            // Its ident is cut from the key's columns (A.identOf).
            function identOf(lg) {
                try { return lg && lg.leg ? A.identOf(lg.leg.fixIcao, lg.leg.fixIcaoStruct) : ""; }
                catch (e) { return ""; }
            }

            function nameAt(n) {
                if (!(n >= 0) || n >= fp.length) return "";
                try {
                    var lg = fp.getLeg(n);
                    if (!lg) return "";
                    return lg.name ? lg.name : identOf(lg);
                }
                catch (e) { return ""; }
            }
            return nameAt(a - 1) + "|" + nameAt(a) + "|" + A.M.segmentName(fp, a);
        } catch (e) { return "||?"; }
    };

    /// The part of the flight plan a leg is in, by the name its heading has on the flight plan page, cut to what is worth
    /// hearing: "ILS 08" of "KABQ – ILS 08", "V263" of "Airway - V263.ABQ", the SID or STAR alone. A missed approach leg is
    /// in the approach's segment. "" where the heading names nothing ("Enroute", "Origin", "Destination", an off-route
    /// Direct-To), "?" while it cannot be told.
    ///
    /// ⚠️ The heading itself is no source: it exists only while a flight plan page is up. This asks what it asks (FPLHeader*.tsx
    /// in msfs-avionics-mirror): the plan's segment and procedure indexes, the airport's own procedures, and FmsUtils.
    A.M.segmentName = function (fp, legIndex) {
        try {
            var details = fp.procedureDetails || {};
            // Asked for as soon as the plan has them, so that the name is there when the leg comes.
            var origin = details.departureIndex >= 0 ? A.M.airport(fp.originAirportIcao || fp.originAirport) : undefined;
            var arrival = details.arrivalIndex >= 0 ? A.M.airport(details.arrivalFacilityIcaoStruct || details.arrivalFacilityIcao) : undefined;
            var destination = A.M.airport(fp.destinationAirportIcao || fp.destinationAirport);

            function nameOf(airport, list, index) {
                if (airport === undefined) return "";              // no procedure loaded
                if (!airport) return "?";
                var procedure = airport[list][index];
                return procedure ? String(procedure.name || "") : "";
            }

            var segment = fp.getSegment(fp.getSegmentIndex(legIndex));
            switch (String(segment.segmentType)) {
                case "Enroute": return segment.airway ? String(segment.airway).split(".")[0] : "";
                case "Departure": return nameOf(origin, "departures", details.departureIndex);
                case "Arrival": return nameOf(arrival, "arrivals", details.arrivalIndex);
                case "Approach":
                case "MissedApproach":
                    if (!destination) return destination === undefined ? "" : "?";
                    var utils = window.garminsdk.FmsUtils, approach = utils.getApproachFromPlan(fp, destination);
                    if (!approach) return "";
                    var parts = utils.getApproachNameAsParts(approach);
                    return [utils.isVtfApproachLoaded(fp) ? "VTF" : "", parts.type, parts.subtype, parts.suffix, parts.runway]
                        .filter(function (s) { return s; }).join(" ");
            }
            return "";
        } catch (e) { return "?"; }
    };

    /// An airport's facility from the G1000's own loader: undefined with no airport, null until it is there. Loading takes a
    /// moment, so the first ask starts it and a later one has it. One that failed is asked for again after half a minute.
    A.M.airport = function (icao) {
        var key = !icao ? "" : typeof icao === "string" ? icao.trim() : [icao.type, icao.region, icao.airport, icao.ident].join("|");
        if (!key || !/\w/.test(typeof icao === "string" ? key : String(icao.ident || ""))) return undefined;
        var held = A._airports || (A._airports = {}), one = held[key];
        if (one && (one.facility || Date.now() - one.at < 30000)) return one.facility;
        one = held[key] = { facility: null, at: Date.now() };
        A.M.el().fms.facLoader.getFacility(window.msfssdk.FacilityType.Airport, icao)
            .then(function (f) { one.facility = f || null; }, function () { });
        return null;
    };

    /// The active flight plan out of the instrument's planner; null with none.
    A.M.activePlan = function () {
        try {
            var p = A.M.el().planner;
            return p && p.hasActiveFlightPlan() ? p.getActiveFlightPlan() : null;
        } catch (e) { return null; }
    };

    /// Open a page by its key. This is the same call the page selector makes when the knob
    /// lands on a page and its timer commits, so nothing is being bypassed.
    ///
    /// ⚠️ A view opened over a page - Waypoint Information, a duplicate-ident picker, the page
    /// selector - swallows the bezel buttons underneath it, so PROC, FPL and the rest silently
    /// do nothing while it is up. CLR does NOT close one (measured live: AS1000_MFD_CLR left
    /// WptInfo exactly where it was); closeActiveView does.
    A.M.goPage = function (key) {
        var vs = A.M.vs();
        if (!vs) return "no instrument";
        if (!A.M.has(key)) return "not available";
        try {
            // Shut any dialog first, or the new page opens UNDERNEATH the one that is up.
            var guard = 0;
            while (A.M.viewKey() !== A.M.pageKey() && guard++ < 6) vs.closeActiveView();

            // ⚠️ A PFD window is a SUBVIEW and an MFD page is not (DA40G-7): opened the other
            // way it is registered but never shown.
            var opened = vs.open(key, A.side() === "PFD");
            if (/ChecklistPage$/.test(key)) A.M.pushChecklistKeys(opened || A.M.view());
            return "ok";
        } catch (e) { return "error " + e; }
    };

    /// ⚠️ The checklist page does not put up its own softkeys (DA40G-42). Every other page does as it opens; the aircraft's
    /// Checklist softkey opens this one and then pushes its menu (Group, Checklist, Check, Exit, EMER), and without that
    /// the page before leaves its keys here. The NG's plugin and the XLS's are alike. Pushed once: a page opened again over
    /// itself has the menu already.
    A.M.pushChecklistKeys = function (page) {
        try {
            var menus = page.props.menuSystem, menu = menus.getMenu("da40-checklist"), stack = menus.menuStack || [];
            if (menu && stack[stack.length - 1] !== menu) menus.pushMenu("da40-checklist");
        } catch (e) { }                                  // the page is open all the same
    };

    /// The hold dialog's heading, "Hold South of MTL": which side of the fix the hold is on.
    /// It is text, not a control, so the field walk never meets it, and it is the one thing
    /// the course and its Inbound/Outbound toggle change: course 000 inbound holds south,
    /// 180 holds north (measured). Found by its words, "" anywhere else.
    A.M.holdSubject = function () {
        var all = document.querySelectorAll(".popout-dialog.open div");
        for (var i = 0; i < all.length; i++) {
            if (!visible(all[i])) continue;
            var t = spacedText(all[i]);
            if (!/^Hold [A-Za-z]+ of$/.test(t)) continue;
            var fix = all[i].nextElementSibling ? spacedText(all[i].nextElementSibling) : "";
            return fix ? t + " " + fix : t;
        }
        return "";
    };

    /// The text of a DIALOG that carries no controls - an instruction, a code, a warning.
    ///
    /// Bounded to dialogs on purpose: the same call on a PAGE would read the entire page
    /// after every keystroke. A dialog is a view that is not the open page, which the
    /// instrument already tells us.
    A.M.dialogText = function () {
        // ⚠️ A whitelist, and it has to be (DA40G-24). There is exactly one view on this
        // instrument whose content IS its text, so it is named and never inferred: the PAGE
        // SELECTOR, while it is fading out, also has no controls and short text, and its view
        // key is still PageSelect.
        var key = A.M.viewKey();
        if (key !== "Auth") return "";

        var view = A.M.view();
        var root = view && view.viewContainerRef && view.viewContainerRef.instance;
        if (!root) return "";

        // spacedText, not text: the Navigraph code sits against the word after it
        // ("BEM7NMMPOR") when the nodes are run together.
        var whole = spacedText(root);
        if (!whole || whole.length > 200) return "";

        return A.M.spellCodes(whole);
    };

    /// A one-off CODE has to be spelled, or it is unusable.
    ///
    /// Navigraph's sign-in shows an eight-character device code the pilot has to type into
    /// a phone. Read as a word it is gone; read a letter at a time it can be written down.
    /// Only runs of capitals and digits with no vowel-shaped word behind them are treated
    /// this way, so ordinary text is left alone.
    A.M.spellCodes = function (str) {
        return str.replace(/\b[A-Z0-9]{6,12}\b/g, function (token) {
            if (!/[0-9]/.test(token) && /^[A-Z]+$/.test(token) && token.length < 8) return token;
            return token.split("").join(" ");
        });
    };

    /// Every field on the page as readable rows, so a pilot can SCAN the page in the window
    /// instead of turning the knob through it and hearing one field at a time.
    A.M.fieldRows = function (walked) {
        var rows = [];
        var f = walked || A.M.fields();
        var lastGroup = null;

        for (var i = 0; i < f.length; i++) {
            if (f[i].kind === "group") continue;

            // The box heading, once, above the fields it contains - the same shape the
            // screen has, so arrowing the window reads like looking at the page.
            if (f[i].group && f[i].group !== lastGroup) {
                rows.push(f[i].group);
                lastGroup = f[i].group;
            }

            // A run of empty slots is one row: the catalog has 99 slots, most of them blank.
            // The slot the cursor is on keeps a row of its own.
            if (f[i].empty && !f[i].focused) {
                var j = i;
                while (j + 1 < f.length && f[j + 1].empty && !f[j + 1].focused) j++;
                var first = /^(\d+)/.exec(f[i].value), last = /^(\d+)/.exec(f[j].value);
                rows.push((f[i].group ? "  " : "") +
                    (j > i && first && last ? "Slots " + first[1] + " to " + last[1] + " empty"
                     : first ? "Slot " + first[1] + " empty" : "Empty"));
                i = j;
                continue;
            }

            var line = (f[i].group ? "  " : "") +
                       (f[i].label ? f[i].label + ": " : "") + (f[i].value || "blank");
            if (f[i].able === false) line += ", dimmed";
            if (f[i].focused) line += "   <-- cursor" + (f[i].active ? ", editing" : "");
            rows.push(line);
        }
        return rows;
    };

    // The open choice list — the dropdown the G1000 puts up when a field is activated: Select
    // Departure, Arrival and Approach, the runway and transition fields, and every setup-page
    // enum. It is a separate overlay view stacked on top, so the field walk describes the
    // page underneath.
    //
    // ⚠️ Ask the instrument whether it is open, not the DOM: `ContextMenuDialog` is the
    // instrument's own name for it, and the view key changes the moment the list is dismissed.
    // THIS overlay does hide honestly (measured: items drop to 0), but the checklist popups
    // do not.
    A.contextMenuLines = function () {
        var open = "";
        try { open = String(A.M.viewKey() || ""); } catch (e) { return []; }
        if (open !== "ContextMenuDialog") return [];

        var host = firstVisible(".contextmenu-background");
        if (!host) return [];

        var items = host.querySelectorAll(".contextmenu-item");
        var lines = [], selected = null, at = 0, n = 0;

        for (var i = 0; i < items.length; i++) {
            if (!visible(items[i])) continue;
            var label = text(items[i]);
            if (!label) continue;
            n++;
            var chosen = classList(items[i]).indexOf("highlight-select") >= 0;
            if (chosen) { selected = label; at = n; }
            lines.push("  " + label + (chosen ? " (selected)" : ""));
        }

        if (!lines.length) return [];

        // Lead with where the knob IS, so a pilot who hears only the first line still knows
        // their position, then let them arrow the list. Same shape as the checklist popups.
        var head = "Choice list open, " + n + " option" + (n === 1 ? "" : "s");
        if (selected) head += ", currently on " + selected + ", " + at + " of " + n;
        lines.unshift(head + ":");
        return lines;
    };

    A.rows = function () {
        // Do not add a pass here for the boxes no field owns: "Page content" already reads every
        // box drawn, and A.groupboxLines marks the unowned ones ", dimmed".
        var rows = A.side() === "MFD" ? A.mfdRows() : A.pfdRows();

        // The open list goes first, on both displays: a choice list is MODAL — it is the only
        // thing the knob and ENT can act on — so it outranks the page underneath.
        var menu = A.contextMenuLines();
        rows = menu.length ? menu.concat(rows) : rows;

        // ⚠️ A dark screen says so, first (DA40G-31). Unpowered, the instrument still answers -
        // "CAS messages: none", "Autopilot: off" - which would read as every standing message
        // clearing at once. The row is a CONTRACT with G1000CasWatcher.DisplayDarkRow (exact
        // text, never indented). Powered, nothing is added.
        if (!A.powered()) rows.unshift("Display power: off");
        return rows;
    };

    // Whether the instrument has power: the VCockpit's #Electricity element, "off" while the
    // master (or the screen's own breaker) leaves it dark - measured "off" on the C172's PFD
    // cold and dark. Anything but exactly "off" counts as powered, so a page without the
    // element reads as powered.
    A.powered = function () {
        var e = document.getElementById("Electricity");
        return !e || e.getAttribute("state") !== "off";
    };



    // ---------------------------------------------------------------- MFD rows
    //
    // Ordered the way the screen is: what page you are on, the radios and data bar across
    // the top, the engine strip down the side, the page itself, then any window that is
    // open over it, then the softkeys under your fingers.
    A.mfdRows = function () {
        var rows = [];

        // Before the database is acknowledged the MFD has no pages at all, so this comes
        // first and alone - anything else would be reporting empty selectors as facts.
        var startup = A.startup();
        if (startup) {
            rows.push("Display starting up:");
            rows.push("  " + startup);
            var startKeys = A.softkeys();
            for (var z = 0; z < startKeys.length; z++) {
                rows.push("Softkey " + startKeys[z].index + ": " +
                    (startKeys[z].label || "blank") +
                    (startKeys[z].disabled && startKeys[z].label ? ", dimmed" : ""));
            }
            return rows;
        }

        var win = "";
        try { win = A.M.windowName(A.M.viewKey()); } catch (e) { win = ""; }
        rows.push(win ? "Window: " + win + ", over " + (A.pageTitle() || "the page")
                      : "Page: " + (A.pageTitle() || "not shown"));

        A.pushUnits(rows);
        A.pushDialog(rows);
        A.pushFields(rows);
        A.pushMfdStatus(rows);
        A.pushMfdPage(rows);
        A.pushMap(rows);

        // A page that tells you how to leave it. The flight plan page carries one, and it
        // is the only place the gesture is written down.
        var prompt = firstVisible(".mfd-fpl-bottom-prompt");
        if (prompt) rows.push(text(prompt));

        A.pushPanes(rows);
        A.pushSoftkeys(rows);
        return rows;
    };

    /// What stands round the page: the data bar, the radios, the engine strip and the map's
    /// orientation. The window lists these apart from the page (A.winRead).
    A.pushMfdStatus = function (rows) {
        var bar = A.navDataBar();
        if (bar.length) rows.push("Data bar: " + bar.join(", "));

        // The frequencies come from A.radios(), never from A.navcom(), which does not say what
        // is tuned. A.radios() reads through firstVisible, so it emits nothing on a display
        // with no radio box rather than reporting a hidden one.
        var radioRows = A.radios();
        for (var r = 0; r < radioRows.length; r++) rows.push("Radio: " + radioRows[r]);
        A.pushComStation(rows);

        // The armed state (standby / inactive / transmitting) is the one thing A.radios()
        // does not carry, so it rides alongside rather than replacing anything.
        var nc = A.navcom();
        for (var r = 0; r < nc.length; r++) {
            if (nc[r].state) rows.push(nc[r].kind + " armed state: " + nc[r].state);
        }

        var eis = A.eis();
        if (eis.length) {
            rows.push("Engine strip:");
            for (var e = 0; e < eis.length; e++) rows.push("  " + A.describeGauge(eis[e]));
        }

        // How the map is oriented - north up, heading up or track up - which changes what
        // every bearing on it means and is a setting the pilot chose.
        var orient = firstVisible(".map-orientation");
        if (orient) rows.push("Map orientation: " + text(orient));
    };

    A.pushMfdPage = function (rows) {
        // Say it once. On a setup page the field walk above and this content walk describe the
        // SAME fields: the walk reports what the knob can reach, in knob order, and this
        // reports what is drawn, in visual order.
        //
        // The field walk KEEPS its copy, because that is the one carrying the cursor and the
        // dimmed marking; this walk drops the repeats and keeps everything the field walk
        // cannot see - Date, Time, MAG VAR, Fuel, Position, and every box with no control
        // behind it. Compared on capital letters and digits, never as plain strings, because
        // the two space and punctuate the same field differently.
        //
        // Inert on every page that emits no field walk: there is then nothing to repeat.
        var page = A.page();
        if (page.length) {
            var already = {};
            for (var k = 0; k < rows.length; k++) {
                var kk = String(rows[k]).toUpperCase().replace(/[^A-Z0-9]/g, "");
                if (kk) already[kk] = true;
            }

            var kept = A.unsaid(page, already);
            if (kept.length) {
                rows.push("Page content:");
                for (var q = 0; q < kept.length; q++) rows.push("  " + kept[q]);
            }
        }
    };

    /// The page's own text that has not been said yet. <paramref name="already"/> holds what has,
    /// each as its capital letters and digits. Shared by the rows and the window's lines.
    A.unsaid = function (page, already) {
            var kept = [];
            for (var g = 0; g < page.length; g++) {
                // ⚠️ A heading is structure, not a repeat. "Date / Time:" names the box the
                // rows under it belong to, so deduping it would leave a value indented beneath
                // nothing. Headings are kept here wherever they appear; only VALUES are said
                // once.
                if (/:$/.test(String(page[g]).trim())) { kept.push(page[g]); continue; }

                // A map's labels are not content: the compass rose letter ("N"), the orientation
                // and "Detail" (each already a row of its own) and the range rings ("1 NM",
                // "2 NM"). The range is said by the Map range row below.
                var mapLabel = String(page[g]).trim();
                if (/^[NESW]$/.test(mapLabel) || /^(HDG|TRK|NORTH|DTK) UP$/.test(mapLabel) ||
                    /^Detail$/.test(mapLabel) ||
                    /^(AUTO\s*)?\d+(\.\d+)?\s*NM$/.test(mapLabel)) continue;

                var pk = String(page[g]).toUpperCase().replace(/[^A-Z0-9]/g, "");
                if (pk && already[pk]) continue;
                kept.push(page[g]);
            }

            // A heading whose values were all said already ("COM Configuration:" on Aux System
            // Setup) announces nothing, so it goes too.
            //
            // A heading survives only if a NON-heading line follows it before the next
            // heading at the same depth or shallower. Depth is the indent, which is how this
            // walk already expresses nesting.
            var indentOf = function (t) { return /^ */.exec(String(t))[0].length; };
            // ⚠️ A line that already has a "LABEL: " is not a heading, whatever it ends with. A
            // checklist condition reads "condition: If ECU A caution persists:"; pruned as an
            // empty heading, it would leave its actions reading as unconditional.
            var isHead = function (t) {
                var s = String(t).trim();
                return /:$/.test(s) && !/:\s/.test(s);
            };

            var pruned = [];
            for (var h = 0; h < kept.length; h++) {
                if (!isHead(kept[h])) { pruned.push(kept[h]); continue; }

                var mine = indentOf(kept[h]), has = false;
                for (var w = h + 1; w < kept.length; w++) {
                    if (indentOf(kept[w]) <= mine) break;      // out of this heading's block
                    if (!isHead(kept[w])) { has = true; break; }
                }
                if (has) pruned.push(kept[h]);
            }
            kept = pruned;

            // A block that came down to nothing but its own headings is not content.
            var anyValue = false;
            for (var v = 0; v < kept.length; v++) {
                if (!isHead(kept[v])) { anyValue = true; break; }
            }
            return anyValue ? kept : [];
    };

    A.pushMap = function (rows) {
        // The map range. The WPT pages and the flight plan catalogue each embed a small map,
        // like the Navigation Map, and its range sits in its own .map-range-display.
        //
        // After the page content and checked against the rows so far, so that a page which has
        // said its range does not say it twice.
        var range = firstVisible(".map-range-display");
        if (range) {
            var rangeText = spacedText(range);
            if (rangeText) {
                var saidAlready = false;
                var rk = rangeText.toUpperCase().replace(/[^A-Z0-9]/g, "");
                for (var rr = 0; rr < rows.length && !saidAlready; rr++) {
                    if (String(rows[rr]).toUpperCase().replace(/[^A-Z0-9]/g, "").indexOf(rk) >= 0)
                        saidAlready = true;
                }
                if (!saidAlready) rows.push("Map range: " + rangeText);
            }
        }

        // ⚠️ The declutter level's number is in the class and not in the text, and its
        // full-detail state renders nothing at all.
        //
        // The indicator element reads the bare word "Detail"; which level is selected is
        // carried on its class and drawn as a filled bar. Measured live through the whole
        // cycle of the Detail softkey:
        //
        //     indicator absent   softkey "Detail All"   full detail
        //     detail-3           softkey "Detail-1"     one level decluttered
        //     detail-2           softkey "Detail-2"     two levels
        //     detail-1           softkey "Detail-3"     three levels
        //
        // and it wraps All -> -1 -> -2 -> -3 -> All. So the class COUNTS DOWN as the screen
        // counts up, and the level a pilot sees is 4 minus the class number: never read out the
        // raw class number, which disagrees with the softkey's label.
        var detailShown = firstVisible(".map-detail");
        if (detailShown) {
            var lvl = /(?:^|\s)detail-(\d+)(?:\s|$)/.exec(String(detailShown.className || ""));
            if (lvl) rows.push("Map detail: minus " + (4 - parseInt(lvl[1], 10)));
        } else if (range) {
            // No indicator, but there IS a map on this page - that is full detail, which the
            // display shows by drawing no declutter marker at all.
            rows.push("Map detail: all");
        }
    };

    // One gauge as one sentence. A gauge that prints a number says the number; a gauge
    // that only draws a needle says where the needle is, which is all the screen shows.
    A.describeGauge = function (g) {
        var parts = [];

        if (g.value) parts.push(g.value);

        for (var i = 0; i < g.bands.length; i++) {
            var b = g.bands[i];
            var where = b.colour + (b.percent >= 0 ? " " + b.percent + " percent along" : "");
            // Two needles on one scale are the two fuel tanks, left then right, and
            // saying which is which is the whole value of reading that gauge.
            parts.push(g.bands.length > 1 ? (i === 0 ? "left " : "right ") + where : where);
        }

        if (!g.value && !g.bands.length) parts.push("no reading");
        if (g.scale && g.bands.length) parts.push("scale " + g.scale.low + " to " + g.scale.high);
        if (g.alert) parts.push(g.alert);

        return g.label + ": " + parts.join(", ");
    };

    // ---------------------------------------------------------------- PFD rows
    /// The messages, the autopilot's modes and the navigation source. <paramref name="forWindow"/>: the modes a line each
    /// (A.modeRows), for the window; without it, the one row the CAS watcher reads.
    A.pushMessagesAndModes = function (rows, forWindow) {
        var cas = A.cas();
        rows.push("CAS messages: " + (cas.length === 0 ? "none" : cas.length));
        for (var i = 0; i < cas.length; i++) {
            var label = cas[i].severity === "warning" ? "WARNING"
                : cas[i].severity === "caution" ? "Caution"
                : cas[i].severity === "status" ? "Status" : "Advisory";
            rows.push("  " + label + ": " + cas[i].text);
        }

        // The Alerts window's messages, open or not. Scheduler reminders ("SCHEDULER 1 -
        // FUEL XFER") and the system messages live only there; a sighted pilot is told by the
        // Alerts softkey flashing. The list stays in the DOM with the window shut (opacity 0).
        // ⚠️ The row prefix is a CONTRACT with G1000CasWatcher.AlertsNotOnCas.
        var alerts = A.alertMessages();
        if (alerts.length) {
            rows.push("Alert messages: " + alerts.length);
            for (var am = 0; am < alerts.length; am++) rows.push("  " + alerts[am]);
        }

        if (forWindow) {
            A.modeRows().forEach(function (row) { rows.push(row); });
        } else {
            // ⚠️ A CONTRACT with G1000CasWatcher, which speaks the mode changes from this one row (DA40G-41).
            var f = A.fma();
            // Lateral before vertical, which is the order the strip is drawn in.
            // The yaw damper sits with the autopilot, so the vertical target stays the LAST
            // field - the CAS watcher strips it from its comparison (see A.fma).
            var modes = [f.autopilot, f.yawDamper, f.lateral, f.vertical]
                .filter(function (x) { return x; });
            rows.push("Autopilot: " + (modes.length ? modes.join(", ") : "off"));
            // ⚠️ A CONTRACT with G1000CasWatcher.UnacknowledgedOf.
            var waits = A.toAcknowledge();
            if (waits) rows.push("CAS to acknowledge: " + waits);
        }

        var n = A.nav();
        rows.push("Navigation source: " + (n.source || "not shown")
            + (n.sensitivity ? ", " + n.sensitivity : "")
            + (n.suspended ? ", SUSPENDED" : ""));
        var course = A.courseRow();
        if (course) rows.push(course);
        if (n.crossTrack) rows.push("Cross track: " + n.crossTrack);
        if (n.message) rows.push("GPS message: " + n.message);
    };

    A.pfdRows = function () {
        var rows = [];
        A.pushMessagesAndModes(rows);

        // The radios, which A.pushMfdStatus pushes for the MFD.
        var pfdRadios = A.radios();
        for (var r = 0; r < pfdRadios.length; r++) rows.push("Radio: " + pfdRadios[r]);
        A.pushComStation(rows);

        var pfdNc = A.navcom();
        for (var r = 0; r < pfdNc.length; r++) {
            if (pfdNc[r].state) rows.push(pfdNc[r].kind + " armed state: " + pfdNc[r].state);
        }

        var wins = A.pfdWindows();
        for (var w = 0; w < wins.length; w++) rows.push(wins[w]);

        A.pushUnits(rows);

        // The PFD's popouts - the transponder, the timer, the nearest-airport window - are
        // built from the same controls as the MFD's setup pages, so the same reader serves
        // them and a pilot can scan a popout instead of turning through it.
        A.pushDialog(rows);
        A.pushFields(rows);

        A.pushPanes(rows);
        A.pushSoftkeys(rows);
        return rows;
    };

    /// The open message dialog - the G1000's yes/no box (.popout-dialog.msgdialog): its
    /// question and its buttons, the focused one marked, as ONE row placed before the fields.
    A.dialogSay = function () {
        var box = firstVisible(".popout-dialog.msgdialog.open");
        if (!box) return "";
        var question = spacedText(box.querySelector(".msgdialog-content"));
        // ⚠️ The buttons keep their own order and the focused one is marked: putting the
        // focused one first would sound as if the dialog had changed when only the cursor moved.
        //
        // ⚠️ "OK selected", NOT "OK, selected": with the comma, "OK, selected, CANCEL" sounds
        // like CANCEL is the one selected.
        var buttons = box.querySelectorAll(".action-button");
        var labels = [];
        for (var i = 0; i < buttons.length; i++) {
            if (!visible(buttons[i])) continue;
            var label = text(buttons[i]);
            if (!label) continue;
            labels.push(label +
                (classList(buttons[i]).indexOf("highlight-select") >= 0 ? " selected" : ""));
        }
        var parts = [];
        if (question) parts.push(question);
        if (labels.length) parts.push(labels.join(", "));
        return parts.join(", ");
    };

    A.pushDialog = function (rows) {
        var said = A.dialogSay();
        if (said) rows.push("Dialog: " + said);
    };

    /// The editable fields of the page, with their values, and which one the cursor is on. The
    /// values come from the instrument's own controls, not from what the page draws.
    A.pushFields = function (rows) {
        // One walk for the rows and the count.
        var walked = [], fields = [];
        try { walked = A.M.fields(); fields = A.M.fieldRows(walked); } catch (e) { fields = []; }
        if (!fields.length) return;

        // The COUNT is fields, not rows: the box headings are in the list too.
        var n = walked.length || fields.length;

        var on = null;
        try { on = A.M.cursor(); } catch (e) { on = null; }
        var side = "";
        try { if (A.M.viewKey() === "HoldAt") side = A.M.holdSubject(); } catch (e2) { side = ""; }
        if (side) rows.push(side);
        rows.push("Fields (" + n + "), cursor " +
            (on === null ? "unknown" : on ? "on" : "off") + ":");
        for (var i = 0; i < fields.length; i++) rows.push("  " + fields[i]);
    };

    A.pushPanes = function (rows) {
        var panes = A.panes();
        for (var p = 0; p < panes.length; p++) {
            rows.push(panes[p].title + ":");
            for (var q = 0; q < panes[p].lines.length; q++) rows.push("  " + panes[p].lines[q]);
        }
    };

    A.pushSoftkeys = function (rows) {
        var keys = A.softkeys();
        for (var k = 0; k < keys.length; k++) {
            var key = keys[k];
            rows.push("Softkey " + key.index + ": "
                + (key.label || "blank")
                + (key.value ? " " + key.value : "")
                + (key.active ? ", lit" : "")
                + (key.label && key.lit !== null ? (key.lit ? ", on" : ", off") : "")
                // A blank slot reads "blank" and never ", dimmed": no label means nothing is
                // greyed out, it means the key does nothing here at all.
                + (key.disabled && key.label ? ", dimmed" : ""));
        }
    };

    /// A placeholder is "blank", with no unit and no dashes. The G1000 draws a value it does
    /// not have as dashes ("––––", "———", "--:--") or underscores, and the unit stays drawn
    /// beside it ("GS –––– KT"). Said once, for every row and every read-back: "blank". A
    /// single minus sign is a negative number and is untouched.
    // ⚠️ "<--" is the field list's cursor marker ("Select Approach   <-- cursor"), not a
    // placeholder, so a dash run straight after "<" is left alone. Every dash code point the
    // G1000 draws is covered - hyphen, en and em dash, minus sign, figure dash - because it
    // mixes them in one run ("––––‐"). Underscore runs ("______", "_ _ _ _") are the same
    // placeholder.
    A.tidy = function (s) {
        return String(s)
            // The Garmin font draws Direct-To (the D with an arrow) as "Ð": "VNV Ð" is the
            // VNV Direct-To softkey.
            .replace(/Ð/g, "Direct-To")
            .replace(/(^|[^<])[\-‐‑‒–—―−]{2,}(?::[\-‐‑‒–—―−]{2,})*/g, "$1blank")
            // Underscores straight after an ident pad it to the box's width ("LOWG__"):
            // they are dropped, not read. A run standing on its own is an empty box.
            .replace(/([A-Za-z0-9])_+/g, "$1")
            .replace(/_(?:\s?_)+/g, "blank")
            .replace(/blank[\-‐‑‒–—―−]+/g, "blank")
            .replace(/blank\s*(?:°|(?:NM|KT|FT|FPM|GPH|IN|HPA|feet|knots|degrees)\b)/g, "blank");
    };

    // ====================================================== THE NAVIGATION MAP AS TEXT
    //
    // The map is drawn on canvases, so it is read from the objects it draws from: the page's own `compiledMap.context`
    // (published source: NextGenNavMapBuilder; the plugins' Navigation Map page is built by the same call). Only what it
    // draws at its present range and settings is listed, one line each.
    //
    // A line is { t: words, on: the object it is about, moving: true when it changes with the aeroplane }.
    A.Map = {};

    /// ⚠️ The map is read on a budget (DA40M-2): the window polls the display all the time, and a dense area holds hundreds of
    /// waypoints. What moves is read at most every 2 s and the rest every 5, unless the range, the orientation, the detail
    /// or what is drawn has changed.
    A.Map.QUICK_MS = 2000;
    A.Map.SLOW_MS = 5000;

    A.Map.module = function (ctx, key) { try { return ctx.model.getModule(key) || null; } catch (e) { return null; } };

    /// The aeroplane on this map, { lat, lon, hdg } with the true heading; null while the map has no position.
    A.Map.own = function (ctx) {
        var m = A.Map.module(ctx, "ownAirplaneProps"), p = m && A.M.get(m.position), h = m ? A.M.get(m.hdgTrue) : NaN;
        return p && isFinite(p.lat) && isFinite(p.lon) && isFinite(h) ? { lat: p.lat, lon: p.lon, hdg: h } : null;
    };

    var RAD = Math.PI / 180, NM_PER_RAD = 3440.065;

    /// How far, in miles, and in which true direction one place is from another.
    A.Map.way = function (a, lat, lon) {
        var p1 = a.lat * RAD, p2 = lat * RAD, dl = (lon - a.lon) * RAD;
        var s = Math.sin((p2 - p1) / 2), t = Math.sin(dl / 2), h = s * s + Math.cos(p1) * Math.cos(p2) * t * t;
        return { nm: 2 * Math.asin(Math.min(1, Math.sqrt(h))) * NM_PER_RAD,
                 brg: Math.atan2(Math.sin(dl) * Math.cos(p2), Math.cos(p1) * Math.sin(p2) - Math.sin(p1) * Math.cos(p2) * Math.cos(dl)) / RAD };
    };

    /// An angle as -180 to 180, right positive.
    A.Map.turn = function (deg) { return ((deg % 360) + 540) % 360 - 180; };

    /// "38.0 NM, 10° right", "12.0 NM ahead", as the Fenix's and the 757's navigation displays say a place.
    A.Map.where = function (own, way) {
        var rel = Math.round(A.Map.turn(way.brg - own.hdg)), nm = way.nm.toFixed(1) + " NM";
        if (rel === 0) return nm + " ahead";
        if (Math.abs(rel) === 180) return nm + " behind";
        return nm + ", " + Math.abs(rel) + "° " + (rel > 0 ? "right" : "left");
    };

    /// Whether a place is on the map's visible part. The strip along its top lies under the data bar (the map's dead zone).
    A.Map.inView = function (ctx, lat, lon) {
        var p = ctx.projection.project({ lat: lat, lon: lon }, new Float64Array(2)), v = A.Map.bounds(ctx);
        return p[0] >= v[0] && p[0] <= v[2] && p[1] >= v[1] && p[1] <= v[3];
    };
    A.Map.bounds = function (ctx) {
        var size = ctx.projection.getProjectedSize(), dead = A.M.get(ctx.deadZone) || [0, 0, 0, 0];
        return [dead[0], dead[1], size[0] - dead[2], size[1] - dead[3]];
    };

    /// The way a leg's path runs at one end, in degrees true: the tangent of its circle there (GeoCircle.bearingAt in the source).
    A.Map.courseAt = function (leg, end) {
        var path = leg && leg.calculated && leg.calculated.flightPath;
        var v = path && path.length ? path[end ? path.length - 1 : 0] : null;
        if (!v) return NaN;
        var la = (end ? v.endLat : v.startLat) * RAD, lo = (end ? v.endLon : v.startLon) * RAD;
        var p = [Math.cos(la) * Math.cos(lo), Math.cos(la) * Math.sin(lo), Math.sin(la)], c = [v.centerX, v.centerY, v.centerZ];
        var t = [c[1] * p[2] - c[2] * p[1], c[2] * p[0] - c[0] * p[2], c[0] * p[1] - c[1] * p[0]];
        var east = -Math.sin(lo) * t[0] + Math.cos(lo) * t[1];
        var north = -Math.sin(la) * Math.cos(lo) * t[0] - Math.sin(la) * Math.sin(lo) * t[1] + Math.cos(la) * t[2];
        return Math.abs(east) + Math.abs(north) < 1e-9 ? NaN : Math.atan2(east, north) / RAD;
    };

    A.Map.legName = function (leg) {
        return leg ? leg.name || (leg.leg ? A.identOf(leg.leg.fixIcao, leg.leg.fixIcaoStruct) : "") : "";
    };

    /// The legs still to be flown, the active one first; none without a plan. The missed approach is no part of the route
    /// until it is flown.
    A.Map.legsAhead = function () {
        var fp = A.M.activePlan(), at = fp ? fp.activeLateralLeg : -1, MISSED = 2, legs = [];
        if (!fp || !(at >= 0) || at >= fp.length) return legs;
        var missed = !!(fp.getLeg(at).flags & MISSED);
        for (var i = at; i < fp.length; i++) {
            var leg = fp.getLeg(i);
            if (!missed && leg.flags & MISSED) break;
            legs.push(leg);
        }
        return legs;
    };

    A.Map.simVar = function (name, unit) {
        try { return typeof SimVar === "undefined" ? NaN : Number(SimVar.GetSimVarValue(name, unit)); } catch (e) { return NaN; }
    };

    /// The active leg, how far off it the aeroplane is, the next turn, and the rest of the route.
    A.Map.route = function (ctx, own) {
        var fp = A.M.activePlan(), at = fp ? fp.activeLateralLeg : -1, out = [];
        if (!fp || !(at >= 0) || at >= fp.length) return [{ t: "Active leg: none" }];
        var from = at > 0 ? A.Map.legName(fp.getLeg(at - 1)) : "", to = A.Map.legName(fp.getLeg(at)) || "a point with no name";
        var nm = A.Map.simVar("GPS WP DISTANCE", "nautical miles");
        out.push({ t: "Active leg: " + (from ? from + " to " + to : "to " + to) + (nm > 0 ? ", " + nm.toFixed(1) + " NM" : ""), moving: true });

        // The G1000 writes this one with the left positive (GpsSynchronizer.onXtkChanged).
        var off = A.Map.simVar("GPS WP CROSS TRK", "nautical miles");
        if (Math.abs(off) >= 0.05) out.push({ t: "Off route: " + Math.abs(off).toFixed(1) + " NM " + (off > 0 ? "left" : "right"), moving: true });

        var legs = A.Map.legsAhead(), i;
        for (i = 0; i + 1 < legs.length; i++) {
            var next = A.Map.courseAt(legs[i + 1], false), turn = Math.round(A.Map.turn(next - A.Map.courseAt(legs[i], true)));
            if (isNaN(turn)) break;                         // a leg with no path: what comes after it is not known
            if (Math.abs(turn) < 3) continue;               // straight on, to the eye and to the pilot
            var mag = legs[i + 1].calculated.initialDtk;    // magnetic, as the plan shows it
            if (!isFinite(mag)) mag = next - (A.M.get((A.Map.module(ctx, "ownAirplaneProps") || {}).magVar) || 0);
            var course = String((Math.round(mag) % 360 + 360) % 360 || 360);
            while (course.length < 3) course = "0" + course;
            out.push({ t: "Next turn: at " + (A.Map.legName(legs[i]) || "a point with no name") + ", " + (turn > 0 ? "right " : "left ") +
                Math.abs(turn) + "° to " + course, moving: true });
            break;
        }

        for (i = 1; own && i < legs.length; i++) {
            var c = legs[i].calculated, name = A.Map.legName(legs[i]);
            if (!c || !name || !isFinite(c.endLat) || !isFinite(c.endLon) || !A.Map.inView(ctx, c.endLat, c.endLon)) continue;
            out.push({ t: name + ", " + A.Map.where(own, A.Map.way(own, c.endLat, c.endLon)), on: legs[i], moving: true });
        }
        return out;
    };

    /// The other aircraft the map draws, advisories first, then nearest: "1 o'clock, 3.0 NM, 500 feet above, climbing". By the rules of
    /// the layer and its icons (MapSystemTrafficLayer.redrawIntruders, MapTrafficIntruderIcon.drawIcon), as on the Citation.
    A.Map.traffic = function (ctx, own) {
        var layer = ctx.getLayer("traffic"), tm = A.Map.module(ctx, "traffic"), gm = A.Map.module(ctx, "garminTraffic");
        if (!layer || !tm || !A.M.get(tm.show)) return [{ t: "Traffic: off" }];
        // The modes in which the map crosses out its traffic symbol (MapTrafficStatusIndicator.DISABLED_MODES): it looks for
        // no aircraft, so "none" would be wrong. Standby is every parked aeroplane's.
        // ⚠️ Never layer.isVisible(): it is one mode change behind (measured 2026-12-30: hidden in TAOnly, shown in Standby,
        // each time the mode moved), so in the air it said "off" with traffic on. The icons are kept while it is hidden.
        var mode = A.M.get(tm.operatingMode);
        if (/^(Off|Standby|Failed|Test)$/.test(mode)) return [{ t: "Traffic: " + mode.toLowerCase(), moving: true }];
        if (!own) return [];
        var flags = A.M.get(tm.alertLevelVisibility), labels = !gm || A.M.get(gm.showIntruderLabel), found = [];
        var above = A.M.get(tm.altitudeRestrictionAbove).number, below = A.M.get(tm.altitudeRestrictionBelow).number;      // feet
        [0, 1, 2, 3].forEach(function (level) {              // none, proximity, traffic, resolution (TcasAlertLevel)
            if (!(flags & 1 << level)) return;
            layer.intruderIcons[level].forEach(function (icon) {
                var it = icon.intruder, feet = it.relativePositionVec[2] / 0.3048;
                if (it.isPredictionValid === false || icon.isOffScale) return;
                if (level < 2 && (feet > above || feet < -below)) return;
                if (!A.Map.inView(ctx, it.position.lat, it.position.lon)) return;
                var way = A.Map.way(own, it.position.lat, it.position.lon);
                var clock = Math.round(((way.brg - own.hdg) % 360 + 360) % 360 / 30) % 12 || 12;
                var words = clock + " o'clock, " + way.nm.toFixed(1) + " NM", hundreds = Math.round(feet / 100) * 100;
                if (labels && isFinite(feet)) {
                    words += hundreds ? ", " + Math.abs(hundreds) + " feet " + (hundreds > 0 ? "above" : "below") : ", same altitude";
                    var fpm = it.velocityVec[2] * 196.85;
                    if (Math.abs(fpm) >= 500) words += fpm > 0 ? ", climbing" : ", descending";
                }
                found.push({ t: words + (level === 3 ? ", resolution advisory" : level === 2 ? ", traffic advisory" : ""), on: it, moving: true,
                             rank: level < 2 ? 0 : level, nm: way.nm });
            });
        });
        found.sort(function (a, b) { return b.rank - a.rank || a.nm - b.nm; });
        return found.length ? found : [{ t: "Traffic: none", moving: true }];
    };

    var POINT_KINDS = { A: "Airport", V: "VOR", N: "NDB", W: "Fix", U: "User waypoint" };

    /// What an airport's symbol says it is: the H of a heliport, the R of a private or a military field, else an airport
    /// (DefaultWaypointIconImageCache.getForAirport). The colours for a tower and for fuel are not said.
    A.Map.airportWord = function (f) {
        return f.airportClass === 4 ? "Heliport" : f.airportPrivateType === 3 ? "Private airport" : f.airportPrivateType === 2 ? "Military airport" : "Airport";
    };

    /// The waypoints the map draws, of the kinds given and in their order, nearest first: "Airport KLAM, 6.2 NM, 27° right". The
    /// renderer's own entries are read: one with an icon is drawn, whatever setting, range or detail level decided it.
    ///
    /// Flight plan waypoints: those still ahead are the route's lines and are left out here. One already passed, or only on the
    /// missed approach, is on the map like any other and is listed like any other.
    A.Map.points = function (ctx, own, order) {
        var kinds = {}, out = [];
        if (!own) return out;
        var ahead = [];
        try { ahead = A.Map.legsAhead().filter(function (l) { return l.calculated; }); } catch (e) { ahead = []; }
        function onRoute(ident, p) {
            return ahead.some(function (l) {
                return A.Map.legName(l) === ident && A.Map.way({ lat: l.calculated.endLat, lon: l.calculated.endLon }, p.lat, p.lon).nm < 0.5;
            });
        }
        ctx.waypointRenderer.registered.forEach(function (entry) {
            var w = entry.waypoint, f = entry.icon && w && w.facility ? A.M.get(w.facility) : null, p = f ? A.M.get(w.location) : null;
            if (!p) return;
            var kind = String(f.icaoStruct && f.icaoStruct.type || f.icao || "").charAt(0), ident = A.identOf(f.icao, f.icaoStruct);
            if (!ident || order.indexOf(kind) < 0 || !A.Map.inView(ctx, p.lat, p.lon) || onRoute(ident, p)) return;
            (kinds[kind] = kinds[kind] || []).push({ on: w, way: A.Map.way(own, p.lat, p.lon),
                name: (kind === "A" ? A.Map.airportWord(f) : POINT_KINDS[kind]) + " " + ident });
        });
        order.split("").forEach(function (kind) {
            (kinds[kind] || []).sort(function (a, b) { return a.way.nm - b.way.nm; }).forEach(function (f) {
                out.push({ t: f.name + ", " + A.Map.where(own, f.way), on: f.on, moving: true });
            });
        });
        return out;
    };

    // BoundaryType in the source, by number.
    var AIRSPACES = ["airspace", "center", "class A", "class B", "class C", "class D", "class E", "class F", "class G", "tower", "clearance", "ground",
        "departure", "approach", "MOA", "restricted", "prohibited", "warning", "alert", "danger", "national park", "mode C", "radar", "training"];

    /// The airspaces the map draws: "ABQ, class C, to 9400 feet", "SAF, class D, 6500 to 9000 feet". By name, with no distance: an
    /// airspace is an area, and the nearest point of its outline is not on the map to read. A facility's altitudes are metres.
    /// Its box decides whether it is on the map, as the map's own search does, so one just outside a corner can be listed.
    ///
    /// ⚠️ The simulator holds the same airspace once for each source of its data, each with a name of its own (DA40M-6): "ALBUQUERQUE",
    /// "ALBUQUERQUE INTL AIRPORT", "ASW NM C ALBUQUERQUE INTL (C)". Those of one class and the same limits whose boxes lie on
    /// each other are one, by its shortest name. Two that only share their limits are two.
    A.Map.airspaces = function (ctx) {
        var v = A.Map.bounds(ctx), named = {}, out = [];
        function feet(metres) { return Math.round(metres / 0.3048 / 100) * 100; }
        ctx.airspaceRenderManager.getRegisteredAirspaces().forEach(function (a) {
            var f = a.facility, c = [[f.topLeft.lat, f.topLeft.long], [f.topLeft.lat, f.bottomRight.long], [f.bottomRight.lat, f.topLeft.long],
                                     [f.bottomRight.lat, f.bottomRight.long]].map(function (p) {
                var at = ctx.projection.project({ lat: p[0], lon: p[1] }, new Float64Array(2));
                return [at[0], at[1]];
            });
            function side(n, best) { return best.apply(null, c.map(function (p) { return p[n]; })); }
            var onMap = !(side(0, Math.min) > v[2] || side(0, Math.max) < v[0] || side(1, Math.min) > v[3] || side(1, Math.max) < v[1]);
            var AGL = 2, UNLIMITED = 3, floor = feet(f.minAlt), top = feet(f.maxAlt);        // BoundaryAltitudeType
            var words = f.maxAltType === UNLIMITED ? (floor > 0 ? "from " + floor + " feet, no top" : "no top")
                : (floor > 0 ? floor + " " : "") + "to " + top + " feet" + (f.maxAltType === AGL ? " above ground" : "");
            var name = String(f.name || "").trim(), what = (AIRSPACES[f.type] || "airspace") + ", " + words, t = name ? name + ", " + what : what;
            var box = [f.bottomRight.lat, f.topLeft.long, f.topLeft.lat, f.bottomRight.long];      // south, west, north, east
            // One airspace is often several areas with the same name and limits: one line, and the box round them all.
            var one = named[t];
            if (!one) named[t] = { t: t, name: name, what: what, on: f, box: box, onMap: onMap };
            else {
                one.onMap = one.onMap || onMap;
                if (f.id < one.on.id) one.on = f;            // the same one whatever order they come in
                one.box = [Math.min(one.box[0], box[0]), Math.min(one.box[1], box[1]), Math.max(one.box[2], box[2]), Math.max(one.box[3], box[3])];
            }
        });
        // Each side of the two boxes within half a mile, or a seventh of the box: the sources do not draw it to the yard.
        function sameArea(a, b) {
            return a.every(function (edge, i) { return Math.abs(edge - b[i]) <= Math.max(0.5 / 60, (a[i % 2 + 2] - a[i % 2]) / 7); });
        }
        Object.keys(named).map(function (t) { return named[t]; }).sort(function (a, b) {
            return a.name.length - b.name.length || (a.name < b.name ? -1 : 1);
        }).forEach(function (one) {
            if (one.onMap && !out.some(function (o) { return o.what === one.what && sameArea(o.box, one.box); })) {
                out.push({ t: one.t, on: one.on, moving: true, what: one.what, box: one.box });
            }
        });
        return out.sort(function (a, b) { return a.t < b.t ? -1 : a.t > b.t ? 1 : 0; });
    };

    /// The two pictures that cannot be put into words: only whether each is drawn.
    A.Map.pictures = function (ctx) {
        function state(name, on) { return { t: name + ": " + (on ? "on, not read" : "off") }; }
        var terrain = A.Map.module(ctx, "terrain"), nexrad = A.Map.module(ctx, "nexrad");
        return (terrain ? [state("Terrain", A.M.get(terrain.terrainMode) !== 0)] : []).concat(nexrad ? [state("NEXRAD", A.M.get(nexrad.showNexrad))] : []);
    };

    /// The range, the way up and the detail, in the words the map itself shows.
    A.Map.head = function () {
        var rows = [], range = "", up = "", detail = "";
        A.pushMap(rows);
        rows.forEach(function (r) {
            if (/^Map range: /.test(r)) range = r.replace("Map range: ", "range ");
            else if (/^Map detail: /.test(r)) detail = r;
        });
        var orient = text(firstVisible(".map-orientation")).toUpperCase();
        up = /^HDG/.test(orient) ? "heading up" : /^(TRK|TRACK)/.test(orient) ? "track up" : /^NORTH/.test(orient) ? "north up"
           : /^DTK/.test(orient) ? "desired track up" : orient.toLowerCase();
        return [{ t: "Map: " + [range, up].filter(function (x) { return x; }).join(", ") }].concat(detail ? [{ t: detail }] : []);
    };

    /// The Navigation Map's lines, or null when this page's map cannot be reached (its words are then read as before).
    A.Map.lines = function (page) {
        var ctx = page && page.compiledMap && page.compiledMap.context;
        if (!ctx || !ctx.model || !ctx.projection) return null;
        var now = Date.now(), head = A.Map.head(), key = head.map(function (l) { return l.t; }).join("|"), kept = A.Map.kept;
        if (!kept || kept.ctx !== ctx || kept.key !== key) kept = A.Map.kept = { ctx: ctx, key: key, quickAt: 0, quick: [], slowAt: 0, slow: [], held: "" };

        // One part that cannot be read says so and takes nothing else with it.
        function part(name, read) {
            try { return read(); } catch (e) { return [{ t: name + ": not available" }]; }
        }
        if (Math.abs(now - kept.quickAt) >= A.Map.QUICK_MS) {
            var own = A.Map.own(ctx);
            kept.quick = part("Route", function () { return A.Map.route(ctx, own); }).concat(part("Traffic", function () { return A.Map.traffic(ctx, own); }));
            kept.quickAt = now;

            // The G1000 looks up a new range's waypoints a moment after the key: a list that has grown is not left for the slow beat.
            var held = "";
            try { held = ctx.waypointRenderer.registered.size + "/" + ctx.airspaceRenderManager.getRegisteredAirspaces().length; } catch (e) { held = ""; }
            if (Math.abs(now - kept.slowAt) >= A.Map.SLOW_MS || held !== kept.held) {
                // The fixes last: they are most of a dense map, and would bury the airspaces.
                kept.slow = part("Airports and navaids", function () { return A.Map.points(ctx, own, "AVN"); })
                    .concat(part("Airspaces", function () { return A.Map.airspaces(ctx); }), part("Fixes", function () { return A.Map.points(ctx, own, "WU"); }));
                kept.slowAt = now;
                kept.held = held;
            }
        }
        return head.concat(kept.quick, kept.slow, part("Terrain and NEXRAD", function () { return A.Map.pictures(ctx); }));
    };

    /// The map's lines for the window. ⚠️ A line about an object carries that object's number as a NEGATIVE id (DA40M-3): it keeps the
    /// pilot on "ABQ" or on one aircraft while the list is sorted anew round them, and it is no control, so nothing is pressed.
    A.Map.asLines = function (found) {
        return found.map(function (f) {
            var line = A.W.line(0, "text", f.t, { state: f.moving ? "moving" : "" });
            if (f.on) line.id = -(A.W.idOf(f.on, "__msfsbaMapId") || 0) || 0;
            return line;
        });
    };

    // ====================================================== THE WINDOW'S LINES (Forms/G1000)
    //
    // A.winRead() gives the display as typed lines, each standing for one of the G1000's own
    // controls. The kind comes from the control object: the published source's own fields where it
    // is a stock control, and what it draws where it is not (the aircraft's checklist and the
    // Navigraph pages are minified, so their class names say nothing).
    //
    // ⚠️ A line is known by its id, never by its row number or its text (DA40G-37). The id is an
    // expando on the control object from a counter that never restarts, so a page that redraws
    // between the read and the press leaves the old id pointing at nothing instead of at its
    // neighbour.
    //
    // ⚠️ The counter lives on the page, not on A. This script is installed again at every reconnect
    // and every time a window opens, while the ids stay on the G1000's own controls: a counter that
    // began again would give a new leg the id of an old one, and CLR would reach the old one. It begins at the
    // clock's milliseconds, so a display that restarted does not take up the ids of the one before.
    A.W = {};
    if (!window.__msfsbaNextId) window.__msfsbaNextId = 1 + (Date.now() % 1000000) * 1000;

    A.W.idOf = function (c, field) {
        var name = field || "__msfsbaId";
        if (!c[name]) c[name] = window.__msfsbaNextId++;
        return c[name];
    };

    /// "TEXT" as its capital letters and digits, to tell a repeat from news.
    A.W.key = function (t) { return normKey(t); };

    /// Whether an element is drawn: neither it nor anything round it is hidden or marked hidden.
    A.W.shown = function (el) {
        if (!el || el.nodeType !== 1 || !visible(el)) return false;
        for (var e = el; e && e.nodeType === 1; e = e.parentElement) if (isMarkedHidden(e)) return false;
        return true;
    };

    /// The element a control of the newer system draws itself in: where A.M.f2Element looks, else
    /// the first of its own references that holds one.
    A.W.elementOf = function (c) {
        var known = [c.fixEl, c.icaoEl, c.rootEl];
        for (var k = 0; k < known.length; k++) {
            var e = A.M.inst(known[k]);
            if (e && e.nodeType === 1) return e;
        }
        var found = null;
        try { found = A.M.f2Element(c); } catch (e2) { found = null; }
        if (found) return found;
        var names = Object.getOwnPropertyNames(c);
        for (var i = 0; i < names.length; i++) {
            if (names[i] === "parent" || names[i] === "props") continue;
            var v = A.M.inst(c[names[i]]);
            if (v && v.nodeType === 1) return v;
        }
        return A.W.rowAtPlace(c);
    };

    /// ⚠️ The entries of a list of choices and of the checklist lists keep no element at all
    /// (measured), so each is the row at its place in the list. The list draws its
    /// rows in its controls' own order; when it does not draw as many as it holds, none is guessed.
    A.W.rowAtPlace = function (c) {
        var list = c.parent, box = list && list.itemsContainer ? A.M.inst(list.itemsContainer) : null;
        if (!box || !box.children || box.children.length !== list.length) return null;
        for (var i = 0; i < list.length; i++) if (list.getChild(i) === c) return box.children[i];
        return null;
    };

    A.W.closest = function (el, sel) { return el && el.closest ? el.closest(sel) : null; };

    /// The view whose controls the pilot is working. The page selector is a view the G1000 shows
    /// for a second over a page while a knob turns; the page under it is what is read.
    A.W.view = function () {
        if (A.M.viewKey() === "PageSelect") {
            var vs = A.M.vs();
            return A.M.get(vs.openPage) || A.M.view();
        }
        return A.M.view();
    };
    A.W.viewKey = function () {
        var k = A.M.viewKey();
        return k === "PageSelect" ? A.M.pageKey() : k;
    };

    /// The select control inside a control: itself, or the one a GenericControl wraps (the
    /// procedure pages wrap each selector so).
    A.W.selectIn = function (c) {
        if (c.MenuItems !== undefined || c.menuItems !== undefined) return c;
        try {
            var kid = c.props && c.props.children && c.props.children[0] && c.props.children[0].instance;
            if (kid && kid.menuItems !== undefined) return kid;
        } catch (e) { }
        return null;
    };

    /// The text input of a control: a waypoint box's, a WPT page's facility box's, or its own.
    A.W.inputOf = function (c) {
        var ic = A.M.inst(c.inputComponentRef);
        if (!ic) {
            var box = A.M.inst(c.input);
            if (box) ic = A.M.inst(box.inputComponentRef);
        }
        if (!ic && typeof c.getText === "function" && c.dataEntry) ic = c;
        return ic && typeof ic.setText === "function" ? ic : null;
    };

    A.W.isEditingText = function (c) {
        var ic = A.W.inputOf(c);
        try { return !!(ic && ic.getIsActivated()); } catch (e) { return false; }
    };

    /// Every control of the view the cursor can visit, in the knob's order, each with the path
    /// from the view down to it: [{ c, path }]. A path entry is {sc, c}, one per scroll
    /// controller of the older system; the newer one adds none, its controls know their parent.
    A.W.controls = function (view) {
        var out = [], seen = [];
        function add(c, path) {
            if (seen.indexOf(c) >= 0) return;   // a page may register one list twice
            seen.push(c);
            out.push({ c: c, path: path });
        }
        function newer(c, path) {
            // A leg, a number and an altitude hold controls of their own and are one line each.
            var n = c.length || 0;
            if (!n && c.itemsContainer) return;       // an empty list
            if (c.fixEl || c.digitValues || c.inputGroupRef || !n) { add(c, path); return; }
            for (var i = 0; i < n; i++) {
                var kid = c.getChild(i);
                if (kid) newer(kid, path);
            }
        }
        function older(sc, path, depth) {
            var n = 0;
            try { n = sc.getControlsCount(); } catch (e) { return; }
            for (var i = 0; i < n; i++) {
                var c = sc.controls[i], here = path.concat([{ sc: sc, c: c }]);
                if (A.W.inputOf(c)) { add(c, here); continue; }
                var inner = c.control;
                if (inner && inner._UICONTROL_ !== undefined) {
                    if (inner.digitValues || !(inner.length > 0)) add(c, here);
                    else newer(inner, here);
                    continue;
                }
                if (c.scrollController && depth < 5) { older(c.scrollController, here, depth + 1); continue; }
                add(c, here);
            }
        }
        if (view.scrollController) older(view.scrollController, [], 0);

        var roots = [];
        var sub = A.M.inst(view.currentPage);
        if (sub && sub._UICONTROL_ !== undefined) roots = [sub];
        else roots = A.M.f2Roots(view);
        for (var r = 0; r < roots.length; r++) {
            // A root inside another root is reached through it.
            var inside = false;
            for (var p = roots[r].parent; p; p = p.parent) if (roots.indexOf(p) >= 0) inside = true;
            if (!inside) newer(roots[r], []);
        }
        return out;
    };

    /// The control a line's id stands for, on the view that is up now; null once it has gone.
    A.W.entry = function (id) {
        if (!(id > 0)) return null;
        var view = A.W.view();
        if (!view) return null;
        var all = A.W.controls(view);
        for (var i = 0; i < all.length; i++) {
            if (all[i].c.__msfsbaId === id || all[i].c.__msfsbaSwapId === id) return all[i];
        }
        return null;
    };

    A.W.isFocused = function (c) {
        try { return typeof c.getIsFocused === "function" ? !!c.getIsFocused() : c.isFocused === true; }
        catch (e) { return false; }
    };
    A.W.isDim = function (c) {
        try {
            var sel = A.W.selectIn(c);
            if (sel && sel !== c && sel.isDisabled) return true;
            if (c._UICONTROL_ !== undefined) {
                for (var p = c; p; p = p.parent) if (p.isDisabled) return true;
                return false;
            }
            return typeof c.getIsFocusable === "function" ? !c.getIsFocusable() : false;
        } catch (e) { return false; }
    };

    var KNOB_HINT = /\s*\(Scroll w\/ inner FMS knob\)/i;

    A.W.line = function (id, kind, t, o) {
        o = o || {};
        return { id: id, kind: kind, text: A.tidy(String(t).replace(/\s+/g, " ").trim()), dim: !!o.dim, cur: !!o.cur, state: o.state || "" };
    };

    /// The list row an element stands in, or the element itself.
    A.W.rowOf = function (el) {
        for (var e = el; e && e.parentElement; e = e.parentElement) {
            if (classList(e.parentElement).indexOf("ui-control-list-content") >= 0) return e;
        }
        return el;
    };

    /// The segment a flight plan row is in: "Enroute", "Origin". A runway or an airport not yet
    /// chosen is no part of its name.
    A.W.segmentOf = function (el) {
        for (var e = el; e && e.nodeType === 1; e = e.parentElement) {
            var h = e.querySelector(".header-name");
            if (h && !h.contains(el)) {
                return spacedText(h).replace(/\s*[-–—]\s*(RW\s*)?blank.*$/i, "").trim() || "Segment";
            }
        }
        return "Flight plan";
    };

    /// Whether the small knob on a leg opens Set Runway instead of Waypoint Information: the
    /// first line under Origin or Destination (FPLDeparture, FPLDestination in the source).
    A.W.setsRunway = function (c, el) {
        if (!A.W.closest(el, "#fpln-departure, #fpln-destination")) return false;
        try { return !!c.parent && c.parent.getChild(0) === c; } catch (e) { return false; }
    };

    /// A label for a field of the newer system: the label drawn before it, its row's title, or its
    /// box's.
    A.W.labelFor = function (el) {
        for (var e = el, up = 0; e && e.nodeType === 1 && up < 3; e = e.parentElement, up++) {
            for (var s = e.previousElementSibling; s; s = s.previousElementSibling) {
                if (s.tagName === "LABEL" || hasClassContaining(s, "title") || hasClassContaining(s, "label")) {
                    var t = spacedText(s);
                    if (t && t.length <= 40 && /[A-Za-z]/.test(t)) return t;
                }
            }
        }
        return A.M.siblingLabelOf(el) || A.M.boxTitleOf(el);
    };

    /// Names for the controls the G1000 leaves without one, or draws beside another's.
    var OWN_NAMES = [
        [".timerref-timer-container", "Timer"], [".timerref-timer-updown", "Timer direction"],
        [".timerref-mins-toggle", "Minimums"], [".timerref-mins-value", "Minimums altitude"],
        [".ADFDME-standby-adf", "ADF standby"], [".ADFDME-adf-select-toggle", "ADF mode"], [".ADFDME-dme-select-toggle", "DME mode"],
        [".pfd-setup-mode-toggle", "Light"], [".pfd-dto-course", "Course"],
        [".mfd-fpl-vnav-fpa", "VNV path angle"]             // a spin button, listed apart from its box
    ];
    A.W.ownName = function (el) {
        if (!el || !el.closest) return "";
        for (var i = 0; i < OWN_NAMES.length; i++) {
            var sel = OWN_NAMES[i][0], first = el.firstElementChild;
            if (el.closest(sel) || (first && first.closest(sel))) return OWN_NAMES[i][1];
        }
        // The backlight window: the row's first box says which light, its others are that light's.
        var row = el.closest(".pfd-setup-row"), light = row ? text(row.querySelector(".arrow-toggle-value")) : "";
        return light ? light + (el.closest(".pfd-setup-mode-switch") ? " mode" : " brightness") : "";
    };

    /// One line for one control, or null for one that is not on the screen or says nothing.
    /// <paramref name="f"/> is what the field walk (A.M.fields) made of it, if it met it.
    A.W.lineOf = function (c, f, over) {
        var o = { dim: A.W.isDim(c), cur: A.W.isFocused(c) };
        var id = A.W.idOf(c);
        var isNewer = c._UICONTROL_ !== undefined;
        var el = isNewer ? A.W.elementOf(c) : A.M.hostOf(c);
        var inner = c.control;
        var number = (c.digitValues && c.inputGroupRef) ? c : (inner && inner.digitValues) ? inner : null;
        if (!el && inner) el = A.W.elementOf(inner);
        var input = A.W.inputOf(c);
        if (!el && input) el = A.M.hostOf(input);
        // The timer's outer div is laid out with no height; what is in it is on the screen.
        if (el && !A.W.shown(el) && !A.W.shown(el.firstElementChild)) return null;
        if (!el && !f) return null;
        // A control that is a whole titled box takes the cursor and does nothing with it; its
        // words come with the page's.
        if (isNewer && !input && el.querySelector(".groupbox-title")) return null;
        // The VNV profile leaves a value it has not got out (A.vnvLines), and with no profile there is no angle to step.
        if (A.W.closest(el, ".mfd-fpl-vnav-fpa") && !/\d/.test(text(el))) return null;
        if (typeof c.getIsVisible === "function" && !c.getIsVisible()) return null;

        // A field with a box and no label of its own takes the box's name: "Transition: VECTORS".
        var own = A.W.ownName(el);
        var said = own ? own + ": " : f ? (f.group ? f.group + (f.label ? ", " : ": ") : "") + (f.label ? f.label + ": " : "") : "";

        // ---- the flight plan
        if (c.fixEl) {
            if (o.dim) return null;                  // a gap between two legs, or a folded airway
            var leg = A.fieldsOf(el);
            if (!leg || !leg.replace(/blank|[\s,_°]|NM|FT/g, "")) return null;
            if (classList(el).indexOf("active-wpt") >= 0) leg += ", active";
            o.cur = o.cur || !!(c.isFocused);
            o.state = A.W.setsRunway(c, el) ? "runway" : "";
            return A.W.line(id, "leg", leg, o);
        }
        if (c.nameContainerRef && A.W.closest(el, ".fix-container")) {
            return o.dim ? null : A.W.line(id, "blank", A.W.segmentOf(el) + ", blank row", o);
        }
        if (el && classList(el).indexOf("header-name") >= 0) {
            if (o.dim) return null;
            // CLR on a heading removes the whole departure, arrival, approach or airway, and the
            // G1000 asks first; on a plain one its own handler does nothing (FPLSection*.onClrHeader).
            var clears = !!(c.props && typeof c.props.onClr === "function");
            // The Origin and Destination headings can be selected for their airport's weather (Space), so they keep their id.
            var ends = !!A.W.closest(el, "#fpln-departure, #fpln-destination");
            return A.W.line(clears || ends ? id : 0, "text", spacedText(el), { state: clears ? "heading" : "" });
        }

        // ---- the aircraft's checklist
        var check = A.W.closest(el, ".Da40-checklist-item-display") ||
                    (A.W.closest(el, ".Da40-checklist-display-list") ? A.W.rowOf(el) : null);
        if (check) {
            var box = check.querySelector(".Da40-checklist-checkbox");
            var words = text(box || check).replace(/\s*\.{2,}\s*/g, " ... ").replace(/\s+/g, " ").trim();
            if (!words) return null;
            if (box) { o.state = A.checklistItemDone(check) ? "checked" : "not checked"; return A.W.line(id, "check", words, o); }
            var note = A.checklistNote(check, words);
            return A.W.line(0, "text", note.text, { state: note.heading ? "heading" : "" });
        }
        if (A.W.closest(el, ".checklist-category")) return A.W.line(id, "combo", "Checklist group: " + text(el), o);
        if (A.W.closest(el, ".checklist-title")) return A.W.line(id, "combo", "Checklist: " + text(el), o);

        // ---- lines the cursor can sit on and nothing can be done to
        if (A.W.closest(el, ".alerts-message, .proc-sequence-item")) {
            return A.W.line(0, "text", A.M.rowText(A.W.closest(el, ".proc-sequence-item")) ||
                spacedText(A.W.closest(el, ".alerts-message")), {});
        }

        // ---- what is typed, chosen and stepped
        if (input) {
            var entry = A.W.closest(A.M.inst(input.textBoxRef) || el, ".wpt-entry") || (el && el.querySelector ? el.querySelector(".wpt-entry") : null);
            var typed = entry ? A.wptEntry(entry) : String(input.getText() || "").replace(/_+$/, "") || "blank";
            if (!said) said = (isNewer ? (A.M.boxTitleOf(el) ? A.M.boxTitleOf(el) + ", " : "") : "") + "Waypoint: ";
            o.cur = o.cur || A.W.isFocused(input);
            return A.W.line(id, "edit", said + typed, o);
        }
        if (number) {
            var numberText = f ? f.value : text(el);
            return A.W.line(id, "number", (said || A.W.lead(el)) + (numberText || "blank"), o);
        }
        if (c.inputCtrls) return A.W.line(id, "digits", (said || A.W.lead(el)) + (f && f.value ? f.value : text(el)), o);
        if (A.M.captionOf(c)) return A.W.line(id, "button", (f && f.group ? f.group + ", " : "") + A.M.captionOf(c), o);
        if (A.W.selectIn(c)) return A.W.line(id, "combo", said + ((f && f.value) || text(el) || "blank"), o);

        var row = A.W.rowOf(el);
        var body = f && f.value ? f.value : row ? A.M.rowText(row) : "";
        if (c.props && c.props.def || A.W.closest(el, ".popout-menu-item")) {
            var stepped = KNOB_HINT.test(body);
            return A.W.line(id, stepped ? "spin" : "menu", body.replace(KNOB_HINT, ""), o);
        }
        if (KNOB_HINT.test(body)) return A.W.line(id, "spin", said + body.replace(KNOB_HINT, ""), o);
        // The approach page's minimums take typed digits; every other number of the older system
        // is stepped.
        if (typeof c.handleMinimumsDigitInput === "function") return A.W.line(id, "number", said + body, o);
        if (c.props && c.props.dataSubject && c.props.increment !== undefined) return A.W.line(id, "spin", said + body, o);
        if (c.props && c.props.options && !isNewer) return A.W.line(id, "spin", said + body, o);

        var stepping = isNewer ? c : inner;
        if (stepping && stepping._UICONTROL_ !== undefined &&
            (stepping.displayValueSub || (stepping.props && (stepping.props.options || stepping.props.fpa)) || stepping.runwayIndex !== undefined)) {
            return A.W.line(id, "spin", A.W.steppedText(stepping, A.W.elementOf(stepping) || el, said), o);
        }

        // ---- a list's entries
        if (A.W.closest(el, ".contextmenu-item")) { o.state = "pick"; o.cur = o.cur || classList(A.W.closest(el, ".contextmenu-item")).indexOf("highlight-select") >= 0; return A.W.line(id, "item", body, o); }
        if (c.icaoEl) {
            // The arrow is on the facility whose details the page shows, cursor or not.
            var arrow = A.M.inst(c.arrowEl);
            o.cur = o.cur || !!(arrow && arrow.style && arrow.style.visibility !== "hidden");
            return A.W.line(id, "item", body, o);
        }
        if (A.W.closest(el, ".mfd-nearest-airport-approach")) return A.W.line(id, "item", body, o);
        var near = A.W.closest(el, ".nearest-airport-item");
        if (near) return A.W.nearestLine(id, near, el, o);
        if (f && f.entry) { o.state = over ? "pick" : ""; return A.W.line(id, "item", body, o); }
        if (A.W.closest(el, ".wpt-dup-listitem, [class*='checklist-selection-list'], [class*='checklist-category-selection-list']")) {
            o.state = "pick";
            return A.W.line(id, "item", body, o);
        }

        // ---- everything else can be pressed, and says so
        if (el && !/[A-Za-z]/.test(body) && body) body = A.W.lead(el) + body;
        return A.W.line(id, "button", said + (body || "blank"), o);
    };

    A.W.lead = function (el) { var t = el ? A.W.labelFor(el) : ""; return t ? t + ": " : ""; };

    /// A stepped value of the newer system in words: a V-speed's row title, a runway's whole box.
    A.W.steppedText = function (c, el, said) {
        var runway = A.M.runwayLine(el);
        if (runway) return runway;
        var row = A.W.closest(el, ".timerref-ref-row");
        if (row) {
            var name = text(row.querySelector(".timerref-ref-title"));
            var unit = c.displayValueSub ? text(row.querySelector(".timerref-ref-unit")) : "";
            return name + (c.displayValueSub ? "" : " shown") + ": " + text(el) + (unit ? " " + unit : "");
        }
        return (said || A.W.lead(el)) + (spacedText(el) || "blank");
    };

    /// The PFD's Nearest window: an airport is a list item, its frequency a button.
    A.W.nearestLine = function (id, item, el, o) {
        function cell(name) { return text(item.querySelector(".nearest-airport-" + name)).replace(/^_+$/, ""); }
        var ident = cell("name");
        if (!ident) return null;
        if (el.querySelector(".nearest-airport-frequency") || A.W.closest(el, ".nearest-airport-frequency")) {
            var mhz = cell("frequency");
            return mhz ? A.W.line(id, "button", [ident, cell("freqtype"), mhz].filter(Boolean).join(" "), o) : null;
        }
        var length = cell("rwy-number");
        return A.W.line(id, "item", [ident, cell("bearing"), cell("distance"), cell("approach"), length ? "runway " + length : ""]
            .filter(Boolean).join(", "), o);
    };

    /// Whether ENT would accept what is being entered: the window says "Press ENT", or a text box
    /// is open.
    A.W.enterPrompt = function (view) {
        var root = A.M.inst(view.viewContainerRef);
        var all = root ? root.querySelectorAll("*") : [];
        for (var i = 0; i < all.length; i++) {
            if (all[i].children.length || !visible(all[i])) continue;
            if (/^Press "?ENT"?\b/i.test(text(all[i]))) return true;
        }
        return false;
    };

    /// ⚠️ The checklist page's group and checklist boxes hand back no element (COWS 1.2.0, whose
    /// checklist plugin registers them so), so they are named by their place: the first two controls, and the
    /// next-checklist button after the items.
    A.W.checklistBox = function (c, before, afterItems) {
        var specs = [[".checklist-category", "Checklist group: ", "combo"], [".checklist-title", "Checklist: ", "combo"],
                     ["[class*='next-checklist-label']", "", "button"]];
        var spec = afterItems ? specs[2] : specs[before];
        var el = spec ? firstVisible(spec[0]) : null;
        return el ? A.W.line(A.W.idOf(c), spec[2], spec[1] + text(el), { cur: A.W.isFocused(c), dim: A.W.isDim(c) }) : null;
    };

    /// The lines of what the pilot is working: a window's controls, or the page's.
    A.W.contentLines = function (view, over) {
        var fields = [], unnamed = 0, items = false, i;
        var onChecklist = /ChecklistPage$/.test(A.W.viewKey());
        try { fields = A.M.fields(view); } catch (e) { fields = []; }
        var all = A.W.controls(view), lines = [], isMenu = /MenuDialog$/.test(A.W.viewKey());
        function fieldOf(c) {
            for (var k = 0; k < fields.length; k++) if (fields[k].ctrl === c) return fields[k];
            return null;
        }

        for (i = 0; i < all.length; i++) {
            var f = fieldOf(all[i].c);
            if (f && f.empty && !f.focused) {
                // A RUN OF EMPTY SLOTS IS ONE LINE (see A.M.fieldRows): the catalog has 99.
                var j = i;
                while (j + 1 < all.length) {
                    var g = fieldOf(all[j + 1].c);
                    if (!g || !g.empty || g.focused) break;
                    j++;
                }
                var first = /^(\d+)/.exec(f.value), last = /^(\d+)/.exec(fieldOf(all[j].c).value);
                lines.push(A.W.line(0, "text", j > i && first && last ? "Slots " + first[1] + " to " + last[1] + " empty"
                    : first ? "Slot " + first[1] + " empty" : "Empty"));
                i = j;
                continue;
            }
            if (f && isMenu) f.group = "";
            var line = null;
            try { line = A.W.lineOf(all[i].c, f, over); } catch (e2) { line = null; }
            if (onChecklist) {
                if (line && (line.kind === "check" || line.kind === "text")) items = true;
                if (!line && !A.W.elementOf(all[i].c)) line = A.W.checklistBox(all[i].c, unnamed++, items);
            }
            if (!line || !line.text) continue;
            lines.push(line);
            if (line.kind === "edit" && A.W.isEditingText(all[i].c) && !A.W.enterPrompt(view)) {
                lines.push(A.W.line(0, "accept", "Accept"));
            }
            // ENT on the ADF frequency at rest swaps it with the active one (ADFFreqInput).
            if (line.kind === "digits" && all[i].c.props && all[i].c.props.adfInputSubject) {
                lines.push(A.W.line(A.W.idOf(all[i].c, "__msfsbaSwapId"), "button", "ADF, swap active and standby"));
            }
        }
        return lines;
    };

    /// The words of the page or window no control owns, under their headings, none said twice.
    A.W.textLines = function (view, over, lines) {
        var already = {}, words = {}, i, out = [];
        function note(t) {
            var k = A.W.key(t);
            if (k) already[k] = true;
        }
        for (i = 0; i < lines.length; i++) {
            var t = lines[i].text;
            note(t);
            note(t + (lines[i].cur ? ", selected" : ""));
            note(t + ", selected");
            note(t + (lines[i].state === "checked" ? ", checked" : ""));
            note(t + " (current)"); note(t + ", checked (current)"); note(t + " (current), checked");
            // "Display Units, Temperature: Celsius" is the box's "Temperature: Celsius" too.
            var comma = t.indexOf(", ");
            if (comma > 0) note(t.substring(comma + 2));
            var w = t.toUpperCase().match(/[A-Z0-9.]+/g) || [];
            for (var n = 0; n < w.length; n++) words[w[n]] = true;
        }

        var body = [], live = [], moves = {};
        if (over && /MenuDialog$/.test(A.W.viewKey())) return out;              // its entries are all it holds
        if (over) {
            var root = A.M.inst(view.viewContainerRef);
            if (root && classList(root).indexOf("popout-dialog") >= 0) {
                var panes = A.panes(root);
                for (i = 0; i < panes.length; i++) body = body.concat(panes[i].lines);
            } else if (A.M.viewKey() === "Auth") {
                var auth = A.M.dialogText();
                if (auth) body.push(auth);
            }
        } else {
            body = A.page(live).map(function (p) { return p.replace(/^\s+empty$/, ""); });
        }
        if (over && A.W.viewKey() === "ADFDME") {
            // The row reader runs the active frequency into the standby one: "890.01400.0".
            var active = text(firstVisible(".ADFDME-active-adf")), row2 = firstVisible(".ADFDME-adf-row2");
            var volume = row2 ? /(\d+)\s*%/.exec(text(row2)) : null;
            body = [active ? "ADF active: " + active : "", volume ? "ADF volume: " + volume[1] + "%" : ""];
        }

        // What a control's line says already, in whatever order or split the page draws it.
        var said = lines.filter(function (l) { return l.id > 0; }).map(function (l) {
            return { key: A.W.key(l.text).replace(/BLANK/g, ""), words: l.text.toUpperCase().match(/[A-Z0-9.]+/g) || [] };
        });
        function repeats(b) {
            var k = A.W.key(b).replace(/BLANK/g, ""), ws = String(b).toUpperCase().match(/[A-Z0-9.]+/g) || [];
            if (!ws.length) return true;
            return said.some(function (l) {
                return (k.length > 3 && l.key.indexOf(k) >= 0) || ws.every(function (w) { return l.words.indexOf(w) >= 0; });
            });
        }
        // An entry window draws a location before it has one, and its small map's own labels.
        function unfilled(b) { return b.replace(/undefined,?/g, "").replace(/,?\s*_,\s*blankblank'/g, "").replace(/^(\s*)[\d.]+ NM( [NESW])?( (NORTH|TRK|HDG|DTK) UP)$/, "$1"); }

        // Tidied first, as the lines above are: "blank FT" and "blank" are one leg, not two.
        body = body.map(function (b) { return unfilled(A.tidy(b)); }).filter(function (b) {
            if (!String(b).trim() || /^\s*Press .*\b(ENT|CLR)\b/i.test(String(b).replace(/"/g, ""))) return false;
            if (/^\s*\d+ (to \d+ )?(empty|blank)$/.test(String(b))) return false;    // the catalog's empty slots, said above
            // A heading is kept or pruned below; "note: If ... be used:" is not one.
            if (/:$/.test(String(b).trim())) return !/:\s/.test(String(b).trim()) || !already[A.W.key(b)];
            if (repeats(b)) return false;
            if (!over) return true;
            // A window's row reader runs a whole row together; one that only repeats the lines
            // above is no news.
            var ws = String(b).toUpperCase().match(/[A-Z0-9.]+/g) || [];
            for (var x = 0; x < ws.length; x++) if (!words[ws[x]] && !/^SELECTED$|^DIMMED$|^EMPTY$/.test(ws[x])) return true;
            return false;
        });
        var kept = A.unsaid(body, already);
        // An engine page's gauges are "moving", like the engine strip's in A.W.asLines (DA40G-2).
        function lineOf(t) { return A.W.line(0, "text", t); }
        live.forEach(function (t) { moves[lineOf(unfilled(A.tidy(t))).text] = true; });
        for (i = 0; i < kept.length; i++) {
            var kl = lineOf(kept[i]);
            if (moves[kl.text]) kl.state = "moving";
            out.push(kl);
        }
        return out;
    };

    /// The rows of the second list and of the PFD at rest, as lines. The rows indented under a
    /// heading there are the CAS messages, the alerts and the engine strip: their state is
    /// "moving", for they change on their own and never because of a key (DA40G-2).
    A.W.asLines = function (rows) {
        return rows.filter(function (r) { return String(r).trim(); }).map(function (r) {
            var kind = /^Altimeter setting: /.test(r) ? "baro" : /^Transponder: /.test(r) ? "xpdr" : "text";
            if (A.side() !== "PFD") kind = "text";
            return A.W.line(0, kind, r, { state: /^ /.test(r) ? "moving" : "" });
        });
    };

    /// The radios: on the PFD, where they are tuned, each frequency is a line of its own.
    A.W.radioLines = function () {
        var out = [];
        A.radioList().forEach(function (r) {
            var name = r.kind + " " + r.n, tail = (r.transmit ? ", transmitting" : "") + (r.failed ? ", failed" : "");
            // ⚠️ The ident follows the active frequency with a space, "active 111.90 ISPT": G1000Changes.First leaves it out by that.
            var active = r.active === null ? "" : " active " + r.active + (r.ident ? " " + r.ident : "");
            if (A.side() === "PFD") {
                if (r.active !== null) out.push(A.W.line(0, "radioactive", name + active + tail));
                if (r.standby !== null) out.push(A.W.line(0, "radiostandby", name + " standby " + r.standby, { state: r.tuning ? "tuning" : "" }));
            } else {
                out.push(A.W.line(0, "text", name + active +
                    (r.standby !== null ? ", standby " + r.standby : "") + (r.tuning ? ", tuning" : "") + tail, { state: "radio" }));
            }
        });
        return out;
    };

    A.W.instrumentRows = function () {
        var rows = [];
        A.pushMessagesAndModes(rows, true);
        return rows.concat(A.pfdWindows());
    };

    A.W.softkeys = function () {
        return A.softkeys().map(function (k) {
            var key = { n: k.index, label: A.tidy((k.label || "") + (k.label && k.value ? " " + k.value : "") + (k.label && k.active ? ", lit" : "")),
                        dim: !!(k.disabled && k.label) };
            if (k.label && k.lit !== null) key.lit = k.lit;
            return key;
        });
    };

    A.W.title = function (view, over) {
        var key = A.W.viewKey();
        // Without its group: "FPL - Active Flight Plan" keeps the page's name waiting on every Page Down.
        if (!over) return A.side() === "PFD" ? "" : A.tidy(A.pageTitle().replace(/^\S+\s+[-–—]\s+/, ""));
        if (key === "MessageDialog" || key === "ContextMenuDialog") return "";
        var lists = [A.M.PFD_WINDOWS, A.M.DIALOGS, A.M.MFD_WINDOWS];
        for (var l = 0; l < lists.length; l++) {
            for (var i = 0; i < lists[l].length; i++) if (lists[l][i][0] === key) return lists[l][i][1];
        }
        if (/ChecklistCategorySelectionPopup$/.test(key)) return "Checklist groups";
        if (/ChecklistSelectionPopup$/.test(key)) return "Checklists";
        if (/MenuDialog$/.test(key)) return "Menu";
        var root = A.M.inst(view.viewContainerRef);
        return (root && text(root.querySelector("h1"))) || "Window";
    };

    /// What is said when a window opens in place of "<title> page open", "" for the usual words. The checklist lists open one
    /// after the other, and a group's checklists say which group: the page behind them names it already.
    A.W.opening = function () {
        var key = A.W.viewKey();
        if (/ChecklistCategorySelectionPopup$/.test(key)) return "Choose a checklist group";
        if (!/ChecklistSelectionPopup$/.test(key)) return "";
        var group = text(document.querySelector(".checklist-category"));
        return "Choose a checklist" + (group ? ", " + A.tidy(group) : "");
    };

    /// The display as typed lines, a JSON string:
    /// { ok, dark, startup, cursor, side, view, page, title, opening, over, question, lines, softkeys, extra },
    /// a line being { id, kind, text, dim, cur, state }. `lines` is the page, or the window open
    /// over it alone; `extra` the radios, the gauges and, under a PFD window, its instruments.
    A.winRead = function () {
        try {
            var r = { ok: true, dark: !A.powered(), startup: false, cursor: false, side: A.side(), view: "", page: "", title: "",
                      opening: "", over: false, question: "", lines: [], softkeys: [], extra: [] };
            if (r.dark) return JSON.stringify(r);

            var starting = r.side === "MFD" ? A.startup() : null;
            r.softkeys = A.W.softkeys();
            if (starting) {
                r.startup = true;
                r.title = "Display starting up";
                r.lines = [A.W.line(0, "text", starting), A.W.line(0, "accept", "Accept")];
                return JSON.stringify(r);
            }

            var view = A.W.view();
            r.view = A.W.viewKey();
            r.page = A.M.pageKey();
            r.over = !!r.view && r.view !== r.page;
            r.cursor = A.M.cursor() === true;
            r.title = A.W.title(view, r.over);
            if (r.over) r.opening = A.W.opening();

            if (view && (r.over || r.side === "MFD")) {
                r.lines = A.W.contentLines(view, r.over);
                if (r.view === "MessageDialog") {
                    var asked = firstVisible(".popout-dialog.msgdialog.open .msgdialog-content");
                    r.question = A.tidy(spacedText(asked));
                } else {
                    r.lines = r.lines.concat(A.W.textLines(view, r.over, r.lines));
                    if (r.over && A.W.enterPrompt(view)) r.lines.push(A.W.line(0, "accept", "Accept"));
                }
            }

            var rows = [];
            if (r.side === "PFD") {
                var instruments = A.W.asLines(A.W.instrumentRows());
                if (r.over) r.extra = instruments;
                else r.lines = instruments;
            } else {
                A.pushMfdStatus(rows);
                A.pushMap(rows);
                // The Navigation Map has no control and is the page the MFD starts on: its words are
                // the page's lines there, and stay in the second list for a small map beside controls.
                if (!r.over && !r.lines.some(function (l) { return l.id > 0; })) {
                    var isMap = function (x) { return /^Map /.test(x); }, map = rows.filter(isMap);
                    var words = map.join(" ").toUpperCase().match(/[A-Z0-9.]+/g) || [];
                    var drawn = r.page === "NavMapPage" ? A.Map.lines(view) : null;
                    r.lines = (drawn ? A.Map.asLines(drawn) : A.W.asLines(map)).concat(r.lines.filter(function (l) {
                        return (l.text.toUpperCase().match(/[A-Z0-9.]+/g) || []).some(function (w) { return words.indexOf(w) < 0; });
                    }));
                    rows = rows.filter(function (x) { return !isMap(x); });
                }
            }
            r.extra = r.extra.concat(A.W.radioLines());
            if (r.side === "PFD") {
                A.pushComStation(rows);
                A.navcom().forEach(function (n) { if (n.state) rows.push(n.kind + " armed state: " + n.state); });
            }
            var round = rows.filter(function (x) { return !/^Radio: /.test(x); });
            A.pushUnits(round);
            r.extra = r.extra.concat(A.W.asLines(round));
            return JSON.stringify(r);
        } catch (e) {
            return JSON.stringify({ ok: false, error: String(e) });
        }
    };

    // ------------------------------------------------------- acting on one line
    //
    // ⚠️ Find, move, check and press in ONE call, and press nothing unless the cursor is on the
    // line (DA40G-36). gotoIndex lands on the NEXT control when the chosen one cannot take the
    // cursor, a page can redraw or a dialog open between two calls, and a press then acts on
    // whatever is there.

    A.W.no = function (why) { return { ok: false, why: why }; };

    /// What the cursor has to be on for a line: a leg is its waypoint's name, not its altitude.
    A.W.targetOf = function (c) {
        if (c.fixEl && c.length > 0) return c.getChild(0);
        return c;
    };

    /// Whether the G1000's cursor is on the target: at every level of the way down to it.
    A.W.landed = function (entry, target) {
        try {
            for (var i = 0; i < entry.path.length; i++) {
                if (entry.path[i].sc.getFocusedUiControl() !== entry.path[i].c) return false;
            }
            if (target._UICONTROL_ === undefined) return A.W.isFocused(target);
            for (var p = target; p; p = p.parent) if (p.isFocused !== true) return false;
            return true;
        } catch (e) { return false; }
    };

    A.W.cursorOn = function (view) {
        if (A.M.cursor() === true) return;
        var sub = A.M.inst(view.currentPage);
        // Airport Information's cursor is its current sub-page's focus, and only the knob push
        // moves it there (A.M.cursor).
        if (sub && sub._UICONTROL_ !== undefined) { A.key("AS1000_" + A.side() + "_FMS_Upper_PUSH"); return; }
        if (typeof view.setScrollEnabled === "function") view.setScrollEnabled(true);
        else if (view.scrollController) view.scrollController.toggleScrollEnabled();
    };

    A.W.moveTo = function (entry, target) {
        try {
            for (var i = 0; i < entry.path.length; i++) {
                var at = entry.path[i];
                if (at.sc.getFocusedUiControl() !== at.c) at.sc.gotoIndex(at.sc.controls.indexOf(at.c));
            }
            if (target._UICONTROL_ !== undefined && !A.W.landed(entry, target)) target.focus("MostRecent");
        } catch (e) { }
    };

    /// The knob's own way there, for a page that does not take the direct move: at most one pass.
    A.W.walkTo = function (entry, target) {
        function where(all) {
            for (var i = 0; i < all.length; i++) if (A.W.landed(all[i], A.W.targetOf(all[i].c))) return i;
            return -1;
        }
        var key = A.M.viewKey(), all = A.W.controls(A.W.view());
        var now = where(all), goal = -1;
        for (var g = 0; g < all.length; g++) if (all[g].c === entry.c) goal = g;
        var knob = "AS1000_" + A.side() + (now > goal ? "_FMS_Lower_DEC" : "_FMS_Lower_INC");
        for (var step = 0; step < all.length; step++) {
            if (A.key(knob) !== "ok" || A.M.viewKey() !== key) return;
            if (A.W.landed(entry, target)) return;
            var next = where(all);
            if (next === now) return;                       // the knob does not move it
            now = next;
        }
    };

    /// Digits for a number field, or null for text it cannot hold: { digits, sign }.
    A.W.digitsFor = function (ctl, str) {
        var m = /^([+-]?)(\d+(?::\d\d)?)$/.exec(String(str || "").trim());
        if (!m) return null;
        var places = ctl.digitValues ? ctl.digitValues.length : 5;
        var signs = ctl.signValues ? ctl.signValues.length : 0;
        var d = m[2].replace(":", "");
        function pad(to) { while (d.length < to) d = "0" + d; }
        if (m[1] === "-" && !signs) return null;
        if (signs && places === 3) {                        // hours and minutes
            pad(4);
            if (d.length > 4 || +d.substring(0, 2) > 23 || +d.substring(2) > 59) return null;
        } else {
            if (m[2].indexOf(":") >= 0) return null;
            if (places === 2) { pad(3); if (d.length > 3 || +d > 360) return null; }   // a course
            else if (d.length > places) return null;
        }
        return { digits: d, sign: signs ? (m[1] === "-" ? -1 : 1) : 0 };
    };

    /// The digits of a control drawn one input each (the timer, the ADF), or null: [d, d, ...].
    A.W.cellsFor = function (c, str) {
        var s = String(str || "").trim(), n = c.inputCtrls.length;
        if (c.props && c.props.adfInputSubject) {
            // 1799.5: the last cell is the tenth.
            if (!/^\d+(\.\d)?$/.test(s)) return null;
            s = s.indexOf(".") < 0 ? s + "0" : s.replace(".", "");
        }
        s = s.replace(/:/g, "");
        if (!/^\d+$/.test(s) || s.length > n) return null;
        while (s.length < n) s = "0" + s;
        var out = [];
        for (var i = 0; i < n; i++) {
            var max = c.inputCtrls[i].props.maxValue, d = +s.charAt(i);
            if (max !== undefined && d > max) return null;
            out.push(d);
        }
        return out;
    };

    A.W.act = function (id, verb, str) {
        var bezel = function (k) { return A.key("AS1000_" + A.side() + "_" + k) === "ok" ? { ok: true } : A.W.no("noinstrument"); };
        var vs = A.M.vs();
        if (!vs) return A.W.no("noinstrument");
        // The page selector swallows every key while it shows.
        if (A.M.viewKey() === "PageSelect") vs.closeActiveView();

        if (!(id > 0)) {
            if (verb === "key") return bezel(str);
            var over = !!A.M.viewKey() && A.M.viewKey() !== A.M.pageKey();
            if (str && str !== A.M.viewKey()) return A.W.no("gone");      // not the window that was read
            if (verb === "back") {
                if (!over) return A.W.no("gone");
                vs.closeActiveView();
                return { ok: true };
            }
            if (verb === "accept") {
                var v = A.M.view(), waiting = !!v && over && A.W.enterPrompt(v);
                var all = v ? A.W.controls(v) : [];
                for (var a = 0; a < all.length && !waiting; a++) waiting = A.W.isEditingText(all[a].c);
                return waiting ? bezel("ENT_Push") : A.W.no("gone");
            }
            return A.W.no("gone");
        }

        var entry = A.W.entry(id);
        if (!entry) return A.W.no("gone");
        var c = entry.c, target = A.W.targetOf(c), i;

        // What the text or the altitude needs, settled before the cursor moves.
        var input = null, number = null, plan = null, cells = null;
        if (A.W.isDim(c)) return A.W.no("dimmed");
        if (verb === "type" || verb === "empty") {
            input = A.W.inputOf(c);
            if (!input || (verb === "type" && !String(str || "").replace(/[^A-Za-z0-9]/g, ""))) return A.W.no("badtext");
        } else if (verb === "altitude" || verb === "altclr") {
            target = null;
            for (i = 0; i < (c.length || 0); i++) if (c.getChild(i).digitValues) target = c.getChild(i);
            if (!target || target.isDisabled) return A.W.no("dimmed");
            if (verb === "altitude" && !/^\d{1,5}$/.test(String(str || ""))) return A.W.no("badtext");
        } else if (verb === "number") {
            number = c.digitValues ? c : (c.control && c.control.digitValues) ? c.control : c;
            plan = A.W.digitsFor(number, str);
            if (!plan) return A.W.no("badtext");
        } else if (verb === "digits") {
            cells = c.inputCtrls ? A.W.cellsFor(c, str) : null;
            if (!cells) return A.W.no("badtext");
        }

        A.W.cursorOn(A.W.view());
        entry = A.W.entry(id);
        if (!entry) return A.W.no("gone");
        A.W.moveTo(entry, target);
        if (!A.W.landed(entry, target)) A.W.walkTo(entry, target);
        if (!A.W.landed(entry, target)) return A.W.no("missed");

        switch (verb) {
            case "focus": return { ok: true };
            case "ent": return bezel("ENT_Push");
            case "inc": return bezel("FMS_Upper_INC");
            case "dec": return bezel("FMS_Upper_DEC");
            case "clr": case "altclr": return bezel("CLR");
            case "directto": return bezel("DIRECTTO");
            case "menu": return bezel("MENU_Push");
            case "open": {
                // The checklist page's boxes open with ENT; the small knob leaves them for the next
                // one (measured).
                return bezel(/ChecklistPage$/.test(A.M.viewKey()) ? "ENT_Push" : "FMS_Upper_INC");
            }
            case "type": return A.M.type(str, input) === "ok" ? { ok: true } : A.W.no("badtext");
            case "empty": input.setText("", 0, true); return { ok: true };
            case "altitude":
                for (i = 0; i < str.length; i++) target.onInteractionEvent(str.charAt(i));
                return bezel("ENT_Push");
            case "number":
                for (i = 0; i < plan.digits.length; i++) {
                    number.onInteractionEvent(plan.digits.charAt(i));
                    if (i === 0 && plan.sign) number.signValues[0].set(plan.sign);
                }
                // An hour or a course accepts itself on its last digit.
                if (number.isEditing !== undefined && !A.M.get(number.isEditing)) return { ok: true };
                return bezel("ENT_Push");
            case "digits":
                if (!c.getIsActivated()) c.activate();
                for (i = 0; i < cells.length; i++) c.inputCtrls[i].props.dataSubject.set(cells[i]);
                return bezel("ENT_Push");
        }
        return A.W.no("gone");
    };

    /// Acts on one line: { ok: true } or { ok: false, why: gone | missed | dimmed | badtext | noinstrument }.
    /// With id 0, "key" sends the bezel key in <paramref name="str"/>; "back" and "accept" act on the
    /// open window, whose view key <paramref name="str"/> is.
    A.winAct = function (id, verb, str) {
        try { return JSON.stringify(A.W.act(id, verb, str)); }
        catch (e) { return JSON.stringify({ ok: false, why: "error", error: String(e) }); }
    };

    // The shared display contract. CoherentDisplayClient is generic: it resolves a view by
    // title needle, installs an agent, and polls `__MSFSBA_DISP.scrape()` for a JSON
    // {ok, rows}.
    window.__MSFSBA_DISP = {
        scrape: function () {
            try {
                return JSON.stringify({ ok: true, rows: A.rows().map(A.tidy) });
            } catch (e) {
                return JSON.stringify({ ok: false, error: String(e) });
            }
        }
    };

    window.__MSFSBA_DA40G1000 = A;

    // MUST return a string containing MSFSBA_DISP_INSTALLED (DA40S-8). CoherentDisplayClient
    // tests for that exact token to decide the agent is in place; anything else leaves
    // _agentInstalled false, so EnsureConnected returns false and the poll loop retries
    // for ever, reporting it only once per socket. The version rides alongside the token.
    return "MSFSBA_DISP_INSTALLED da40-g1000 v" + A.VERSION;
})();
