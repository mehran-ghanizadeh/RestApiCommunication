namespace RestApiCommunication.LogViewer;

/// <summary>
/// The one and only stylesheet the rendered page carries, inlined into a &lt;style&gt; block.
/// </summary>
/// <remarks>
/// No external CSS file — the page has to be readable when opened straight off disk, saved from a
/// browser, or served from a host with no CDN allowance.
/// <para>
/// Every colour is a custom property so the palette exists exactly once per theme. The light values
/// are the defaults and a <c>prefers-color-scheme: dark</c> block overrides them, which is the whole
/// theme mechanism — no toggle, no persisted preference. <c>color-scheme</c> is declared too so form
/// controls and scrollbars follow suit.
/// </para>
/// <para>
/// Split into <see cref="BaseCss"/> (a raw literal, so the braces stay readable) and
/// <see cref="IconCss"/> (concatenated, because it has to interpolate the base64 URIs from
/// <see cref="LogHtmlIcons"/> and CSS braces would have to be doubled inside an interpolated
/// literal). <see cref="Css"/> is the two joined, built once.
/// </para>
/// </remarks>
internal static class LogHtmlStyles
{
    // Declaration order is load-bearing: static fields initialize top to bottom, so IconCss must be
    // assigned before the concatenation below reads it — otherwise Css silently loses every icon rule.
    // BaseCss is a const and therefore order-independent; IconCss is not.
    private const string BaseCss = """
*{box-sizing:border-box}
:root{color-scheme:light dark;--tbsh:#00000033 0 1px 3px;
--bg:#fff;--fg:#1f2328;--mut:#8c959f;--rule:#d8dee4;--pan:#f6f8fa;--brd:#d0d7de;
--hdr:#0550ae;--lbl:#6639ba;--hn:#8250df;--hv:#0a3069;
--url:#0969da;--mth:#1a7f37;--tim:#57606a;
--ok:#1a7f37;--inf:#0969da;--warn:#9a6700;--err:#cf222e;
--tag:#116329;--att:#953800;--val:#0a3069;--cmt:#6e7781;
--key:#0550ae;--str:#0a3069;--num:#953800;--lit:#cf222e;--pun:#6e7781;--flag:#8250df}
@media (prefers-color-scheme:dark){:root{--tbsh:#00000055 0 3px 7px;
--bg:#1e1e1e;--fg:#d4d4d4;--mut:#8a8a8a;--rule:#3a3a3a;--pan:#252526;--brd:#3c3c3c;
--hdr:#4fc1ff;--lbl:#c586c0;--hn:#c586c0;--hv:#ce9178;
--url:#4fc1ff;--mth:#4ec9b0;--tim:#9cdcfe;
--ok:#4ec9b0;--inf:#4fc1ff;--warn:#dcdcaa;--err:#f14c4c;
--tag:#569cd6;--att:#9cdcfe;--val:#ce9178;--cmt:#6a9955;
--key:#9cdcfe;--str:#ce9178;--num:#b5cea8;--lit:#569cd6;--pun:#808080;--flag:#c586c0}}
html,body{margin:0;padding:0;background:var(--bg);color:var(--fg)}
/* Persian and Arabic come from Vazir Code whatever the picker says. The Latin monospace faces either
   have no Arabic coverage or hand it to whatever the OS picks, which drops a proportional face into the
   middle of a monospace payload — and a remote service's Persian hotel or city name is the one thing in these
   captures a reader cannot guess from context. unicode-range is what makes this free: a browser fetches
   a face only for codepoints the page actually renders, so a capture with no Persian in it never asks
   for the file, and the picker keeps its "no request until you choose one" property for every log that
   does not need this. Not offered in the dropdown, because it is not a choice — it is coverage.
   The range is what the font actually carries, read out of its cmap: the Arabic block, the two
   presentation-form blocks and ZWNJ. Arabic Supplement and Arabic Extended-A were dropped from it
   because Vazir Code has no glyph in either, and a declared range only ever costs a download.
   Kurdish (ڕ ڵ ۆ ێ ھ ۋ) it does not have — those fall through to the OS face like any other
   uncovered codepoint, which is the accepted limit of one monospace Persian face. */
@font-face{font-family:"Vazir Code";font-style:normal;font-weight:400;font-display:swap;
src:url(https://cdn.jsdelivr.net/gh/rastikerdar/vazir-code-font/dist/Vazir-Code.woff2) format("woff2");
unicode-range:U+0600-06FF,U+200C-200D,U+FB50-FDFF,U+FE70-FEFF}
/* Vazir Code leads and covers only the ranges above; everything else falls straight through to the
   selection. The var() fallback is the Cascadia Code stack on purpose: it is the default the picker
   preselects, so the page starts in the same face the dropdown claims before any script has run. */
/* Whole-pixel metrics, deliberately. 12.5px on a 1.55 line put glyph boxes and baselines on fractional
   device pixels — 19.375px per line — and a stem that lands between two pixel columns has to be spread
   across both, which is the softness. 13px on a 20px line keeps every box on a whole pixel, and .l's
   min-height matches it in px for the same reason. Deliberately NOT paired with
   -webkit-font-smoothing:antialiased: that does nothing on Windows and on macOS turns subpixel
   antialiasing off, which makes text thinner rather than sharper. */
.doc{font-family:"Vazir Code",var(--mono,"Cascadia Code",Consolas,ui-monospace,"SF Mono",Menlo,"Courier New",monospace);
font-size:13px;line-height:20px;padding:14px 18px 64px}
.l{white-space:pre-wrap;overflow-wrap:anywhere;min-height:20px}
/* A two-column grid so the values line up in one column however long the labels are — "ServiceBase:"
   is four characters longer than "Service:", and a per-row flex with a min-width could only align them
   by guessing a width wide enough for the longest label this grammar will ever carry. max-content
   measures it instead. .fi carries display:contents so its two spans become the grid's items; the rows
   are still their own elements for anything that walks them. */
.fh{padding:0 0 8px;border-bottom:1px solid var(--brd);margin-bottom:6px;
display:grid;grid-template-columns:max-content 1fr;column-gap:10px}
.fh.raw{font-weight:700;color:var(--hdr);font-size:13.5px;display:block}
.fi{display:contents}
.fk{color:var(--mut)}
.fv{color:var(--hdr);font-weight:700}
/* The action banner is a <summary>, so a whole transaction folds from its own pill. display:block is
   what removes the UA disclosure triangle — a summary only draws one while it is display:list-item —
   which leaves the [+]/[-] mask below as the single toggle affordance on the page. */
details.ac>summary.as{display:block;margin:16px 0 4px;cursor:pointer;list-style:none;
-webkit-user-select:none;user-select:none}
/* Three pills, one shape. The action, its ordinal and how long it took are all labels on the same
   transaction, so they share the box exactly and differ only in text colour. Grouped rather than
   written out three times: a duplicated border-radius is a bug waiting for the next change to the
   pill, and these have to stay identical to read as a set. */
.ab,.an,.ad{display:inline-block;padding:2px 12px;border:1px solid var(--brd);border-radius:5px;
background:var(--pan);font-weight:700}
/* Enough to keep three boxes reading as three rather than as one long one with lines through it. */
.ab,.an{margin-right:3px}
.ab{color:var(--lbl)}
/* Leads the row because it is the one pill of fixed width, so the ordinals line up into a column you
   can run an eye down — which is the whole job, given both banners in a capture usually say the same
   thing. Muted all the same: it locates a transaction, it does not describe one. */
.an{color:var(--mut)}
/* Reply Time less Request Time, in the palette's own timestamp colour — so it reads as a time rather
   than as a second ordinal, and follows the theme like every other time on the page. */
.ad{color:var(--tim)}
details.ac>summary:hover :is(.ab,.an,.ad){border-color:var(--mut)}
.rl{border:0;border-top:1px solid var(--rule);margin:3px 0 5px}
.lb{color:var(--lbl);font-weight:700}
.hn{color:var(--hn)}
.hv{color:var(--hv)}
.mt{color:var(--mth);font-weight:700}
/* Reads as a link and acts like one target: clicking the text copies the URL, so it takes the pointer
   a link would have. .ok/.no tint it in place — the caption swap the buttons use would overwrite the
   very text that was just copied.
   A dashed border rather than an underlining text-decoration. A decoration is drawn through the glyphs'
   descenders, which on a URL means every '/', 'p' and 'g' loses its tail into the line — and a URL is
   the one string on the page a reader has to transcribe exactly. The border sits below the box instead,
   and padding-bottom holds it off the text. Colour is left to currentColor so .ok/.no tint the border
   with the text; stating it twice would let the two drift. */
.ur{color:var(--url);border-bottom:1px dashed;padding-bottom:5px;cursor:pointer}
.ur.ok{color:var(--ok)}
.ur.no{color:var(--err)}
/* Status emoji are text, so they came out at the body's 13px and read small beside the icon masks in
   row. Sized just over them — an emoji is drawn inside its em box so it reads smaller than a mask of
   the same nominal size; line-height:1 keeps the taller glyph from stretching the 20px line, and
   the nudge puts it back on the text baseline it grew away from. */
.se{font-size:14px;line-height:1;vertical-align:-2px}
.tm{color:var(--tim)}
.ts{color:var(--mut)}
.px{color:var(--bg);background:var(--warn);font-weight:700;padding:0 4px;border-radius:3px}
.mu{color:var(--mut)}
.tr{color:var(--mut);font-style:italic}
.tb{position:sticky;top:0;z-index:5;display:flex;gap:6px 3px;align-items:center;flex-wrap:wrap;
justify-content:flex-end;background:var(--bg);border-bottom:1px solid var(--brd);
margin:-14px -18px 8px;padding:9px 18px;-webkit-user-select:none;user-select:none;
/* Stated per theme rather than behind a media query: a light theme can be picked while the OS is
   dark, and it would otherwise take the dark shadow. Light gets a tighter, fainter one because a
   heavy drop on a white page reads as dirt rather than depth. */
box-shadow:var(--tbsh)}
/* Height pinned to what .tbtn works out to (13px content + 5px padding + 1px border, twice over),
   because a <select> adds a UA minimum of its own and came out a pixel taller from the same
   padding. Stated rather than derived, so the row is level by construction. */
.thm,.fnt{font:inherit;font-size:11px;line-height:13px;height:25px;padding:0 6px;cursor:pointer;color:var(--fg);
background:var(--pan);border:1px solid var(--brd);border-radius:5px}
.thm:hover,.fnt:hover{border-color:var(--mut)}
/* line-height matches the icon box, so a button with no icon ("wrap: on") is exactly as tall as one
   with. At line-height:1 its content was the 11px text against the others' 15px mask, and it sat a
   visible 4px shorter in the row. */
.tbtn{font:inherit;font-size:11px;line-height:13px;padding:5px 10px;cursor:pointer;color:var(--fg);
background:var(--pan);border:1px solid var(--brd);border-radius:5px;display:inline-flex;align-items:center;gap:5px}
.tbtn:hover{border-color:var(--mut)}
a.tbtn{text-decoration:none}
/* The toolbar holds three different jobs — fold the whole log, take the raw text, set how the page
   looks — so 22px stands between the groups against the 3px column gap within them. That ratio is the
   point: controls that belong together nearly touch, and the seams are unmistakable. Carried as a
   margin on each group's leading control rather than by changing the gap, so the separation survives a
   toolbar that omits the raw actions (an incompressible capture) and one that wraps to two rows —
   where the 6px row gap, not the 3px column one, keeps the rows apart. */
.tb [data-act="openraw"],.tb [data-act="wrap"]{margin-left:19px}
.tb [data-act="wrap"]{margin-right:19px}
.tbtn.ok{color:var(--ok);border-color:var(--ok)}
.tbtn.no{color:var(--err);border-color:var(--err)}
.acts{position:absolute;top:5px;right:6px;z-index:2;display:flex;gap:4px;
-webkit-user-select:none;user-select:none}
.cp{font:inherit;font-size:10.5px;line-height:1;padding:3px 7px;cursor:pointer;color:var(--mut);
background:var(--bg);border:1px solid var(--brd);border-radius:4px;display:inline-flex;align-items:center;gap:4px;
opacity:0;transition:opacity .12s ease}
.bd:hover>.acts>.cp,.cp:focus{opacity:1}
.cp:hover{color:var(--fg);border-color:var(--mut)}
.cp.ok{color:var(--ok);border-color:var(--ok);opacity:1}
.cp.no{color:var(--err);border-color:var(--err);opacity:1}
.hc{display:inline-block;width:15px;height:13px;padding:0;margin-left:7px;cursor:pointer;
vertical-align:-1px;background:transparent;border:0;opacity:0;transition:opacity .12s ease}
.l.hdr:hover>.hc,.l.lb:hover>.hc,details.bk>summary:hover>.hc,.hc:focus{opacity:1}
.hc.ok::before{background-color:var(--ok)}
.hc.no::before{background-color:var(--err)}
@media (hover:none){.cp,.hc{opacity:1}}
/* Payload panels sit a step DARKER than the page in every theme, derived from --bg so a new palette
   needs no entry of its own and none of them can drift. Three declarations, best last: the oklch form
   subtracts a FIXED perceptual lightness, which is the only one that reads as "darker" on both a white
   page and a near-black one — a percentage mix toward black moves #1e1e1e by ~4 luminance points and
   #ffffff by ~31. The two below it are fallbacks for browsers without relative colour syntax and
   without color-mix; each is parse-validated, so an unsupported one is simply dropped. */
.bd{position:relative;background:var(--pan);
background:color-mix(in srgb,var(--bg) 88%,#000);
background:oklch(from var(--bg) calc(l - 0.045) c h);
border:1px solid var(--brd);border-radius:5px;padding:8px 10px;margin:2px 0 6px}
/* Wrapping is the default, and deliberately so: a page of payloads that each scroll on their own means
   a separate scrollbar per panel, every one of them at its own offset, and a long value parked out of
   sight until you go and find it. The toolbar's "wrap" toggle switches the whole page to the other
   reading — no wrap — for when column alignment matters more than seeing every character at once.
   Nothing here sets overflow: unwrapped payloads widen the document and the PAGE scrolls, one
   scrollbar in the place a browser always puts it, rather than one per panel to hunt for. */
.bc{white-space:pre-wrap;overflow-wrap:anywhere;min-height:1.55em}
:root[data-wrap="off"] .bc,:root[data-wrap="off"] .nl,
:root[data-wrap="off"] details.nd>summary{white-space:pre;overflow-wrap:normal}
/* Page-level horizontal scrolling has one consequence that has to be paid for: boxes are laid out at
   the viewport's width, so scrolling right runs the payload off the end of its own panel and onto the
   bare page. Widening .doc to its content fixes every box at once — panels, blocks and the toolbar bar
   all resolve their width against it — at the cost of moving anything anchored to a right edge out of
   reach, which the two rules below give back:
   · the toolbar is clamped to the viewport and pinned left, so its right-aligned controls ride along
     instead of sitting at x=2000 (100vw over-reaches by the scrollbar; the excess is off-screen and
     adds no scroll, the page already being wider);
   · the panel's hover actions become sticky, which glues them to the viewport's right edge within
     their panel. float + zero height keeps them out of the flow exactly as position:absolute did —
     they must not push the first payload line down — and align-items goes with the zero height or the
     buttons stretch to it: .acts is a flex row, so its default `stretch` sized them 8px instead of 20. */
:root[data-wrap="off"] .doc{width:max-content;min-width:100%}
:root[data-wrap="off"] .tb{left:0;max-width:100vw}
:root[data-wrap="off"] .acts{position:sticky;float:right;top:5px;right:6px;height:0;align-items:flex-start}
details.bk{border:1px solid var(--brd);border-left-width:3px;border-radius:0 6px 6px 0;
background:var(--pan);margin:4px 0 10px}
details.bk>summary{cursor:pointer;padding:6px 10px;font-weight:700;
white-space:pre-wrap;overflow-wrap:anywhere;-webkit-user-select:none;user-select:none;list-style:none}
details.bk[open]>summary{border-bottom:1px solid var(--brd)}
details.bk>.bb{padding:4px 10px 8px;background:var(--bg);border-radius:0 0 5px 0}
/* Sideways watermark naming the block you are inside, for when the payload is long enough that its
   summary has scrolled away. Sticky in BOTH axes: `top` rides it down its own block and drops it when
   the block ends, `right` keeps it against the viewport edge once an unwrapped payload has widened the
   page. float + height:0 is the same no-layout trick .acts uses — it must not indent a single line.
   z-index is load-bearing, not decoration: it lands over the Body panel, which is position:relative
   and a later sibling, so at the default `auto` the panel painted straight over it and the watermark
   vanished exactly where it is most wanted — inside a payload. pointer-events:none keeps the text it
   crosses selectable. */
/* The offsets come in pairs because the watermark has two resting places. margin-top/right set where
   it sits while it is still in flow at the head of its block; top/right set where it parks once the
   page has scrolled and it goes sticky — top clearing the toolbar with room to spare rather than
   grazing it. Both were tight enough that the glyphs looked pinned to the block's corner. */
.bl{position:sticky;top:64px;right:14px;float:right;height:0;z-index:1;margin:12px 6px 0 0;
writing-mode:vertical-rl;font-weight:700;font-size:26px;letter-spacing:.16em;text-transform:uppercase;
opacity:.28;pointer-events:none;-webkit-user-select:none;user-select:none}
/* Coloured like the block's own left edge, so the watermark and the border agree at a glance. The
   status rules come last and win over .rs on equal specificity. */
.bk.rq>.bb>.bl{color:var(--mth)}
.bk.rs>.bb>.bl{color:var(--inf)}
.bk.s2>.bb>.bl{color:var(--ok)}
.bk.s3>.bb>.bl{color:var(--inf)}
.bk.s4>.bb>.bl{color:var(--warn)}
.bk.s5>.bb>.bl{color:var(--err)}
details.pn{margin:2px 0 6px}
details.pn>summary{cursor:pointer;padding:1px 0;
-webkit-user-select:none;user-select:none;list-style:none}
.bk.rq{border-left-color:var(--mth)}
.bk.rs{border-left-color:var(--inf)}
.bk.s2{border-left-color:var(--ok)}
.bk.s3{border-left-color:var(--inf)}
.bk.s4{border-left-color:var(--warn)}
.bk.s5{border-left-color:var(--err)}
.c1{color:var(--inf);font-weight:700}
.c2{color:var(--ok);font-weight:700}
.c3{color:var(--inf);font-weight:700}
.c4{color:var(--warn);font-weight:700}
.c5{color:var(--err);font-weight:700}
details.nd>summary{white-space:pre-wrap;overflow-wrap:anywhere;cursor:pointer;list-style:none}
details.nd[open]>summary .cl{display:none}
.nl{white-space:pre-wrap;overflow-wrap:anywhere;padding-left:2ch}
.xt{color:var(--tag)}
.xa{color:var(--att)}
.xv{color:var(--val)}
.xc{color:var(--cmt);font-style:italic}
.xp{color:var(--pun)}
.jk{color:var(--key)}
.js{color:var(--str)}
.jn{color:var(--num)}
.jl{color:var(--lit)}
.jp{color:var(--pun)}
.cc{color:var(--mth);font-weight:700}
.cf{color:var(--flag);font-weight:700}
.cs{color:var(--str)}
.qk{color:var(--key)}
.qv{color:var(--str)}
/* The two joins are padded so a form body or a query string reads as separated pairs rather than one
   unbroken run — "a=1&b=2" is where the eye needs help most, since none of the four tokens has a space
   around it. Horizontal only: vertical padding on an inline span would push its background into the
   lines above and below. Deliberately NOT applied to .ks, the cache-key separator: a key like
   2026-08-12-THR-KIH is one short identifier, and spacing its hyphens out would read as four values. */
.qe{color:var(--mth);font-weight:700;padding:0 3px}
.qs{color:var(--flag);font-weight:700;padding:0 3px}
/* Delimited-key tokens — a cache read's request body. The date takes the palette's own timestamp colour
   so it reads as a date here exactly as it does on a Request Time: line, and the joins take the same
   flag colour a form body's & and = take, because they do the same job. */
.kd{color:var(--tim)}
.kn{color:var(--num)}
.kc{color:var(--str)}
.ks{color:var(--flag);font-weight:700}
/* Stack-trace tokens. Every colour is an existing palette var, so all 18 themes get these four for
   free and none can drift — the same rule the query-separator colours were added under. The split
   worth having is namespace-from-member: a .NET frame is mostly namespace, and what you actually read
   down a trace is the method names, so the qualifier is muted and the member is not. */
.ex{color:var(--err);font-weight:700}
.ek{color:var(--lit)}
.eq{color:var(--mut)}
.em{color:var(--mth);font-weight:700}
.ep{color:var(--key)}
.ef{color:var(--cmt)}
.en{color:var(--num)}

""";

    /// <summary>
    /// Named palettes, selected by <c>data-theme</c> on the root element.
    /// </summary>
    /// <remarks>
    /// No <c>data-theme</c> means "Auto" — the <c>:root</c> defaults plus the
    /// <c>prefers-color-scheme</c> block above, i.e. follow the OS. A theme block wins over that media
    /// query without needing <c>!important</c> or a particular source order: <c>:root[data-theme=…]</c>
    /// carries an attribute selector and so outranks the bare <c>:root</c> inside the query.
    /// <para>
    /// <b>Syntax colours are the themes' own published token values</b>, read out of each extension's
    /// theme JSON (several needed their marketplace VSIX unzipped, because the publisher has no
    /// discoverable repo or generates the themes at build time). The chrome (<c>--rule</c>, <c>--pan</c>,
    /// <c>--brd</c>, <c>--mut</c>) and the four status colours are <b>derived</b> in-family, because this
    /// page needs UI surfaces and 2xx/3xx/4xx/5xx semantics that an editor theme does not define.
    /// </para>
    /// <para>
    /// Two faithfulness notes. Where a theme states a token colour with alpha (Code+ Dark Brown's
    /// <c>#fefefe40</c> comment) the value here is flattened: those
    /// composite against the editor background, and this page puts payloads on a panel of its own. And
    /// the Black theme's page background really is <c>#000</c>, so it is the one palette where the
    /// darker-payload-panel step cannot exist — the panel border alone delineates it there.
    /// </para>
    /// </remarks>
    private const string ThemeCss = """
:root[data-theme="vscode-light"]{--tbsh:#00000033 0 1px 3px;
--bg:#fff;--fg:#000;--mut:#767676;--rule:#e5e5e5;--pan:#f3f3f3;--brd:#d4d4d4;
--hdr:#00f;--lbl:#af00db;--hn:#001080;--hv:#a31515;
--url:#0451a5;--mth:#098658;--tim:#767676;
--ok:#098658;--inf:#0451a5;--warn:#b5670f;--err:#cd3131;
--tag:#800000;--att:#e50000;--val:#a31515;--cmt:#008000;
--key:#0451a5;--str:#a31515;--num:#098658;--lit:#00f;--pun:#000;--flag:#af00db}
:root[data-theme="vscode-dark"]{--tbsh:#00000055 0 3px 7px;
--bg:#1e1e1e;--fg:#d4d4d4;--mut:#8a8a8a;--rule:#3a3a3a;--pan:#252526;--brd:#3c3c3c;
--hdr:#4fc1ff;--lbl:#c586c0;--hn:#c586c0;--hv:#ce9178;
--url:#4fc1ff;--mth:#4ec9b0;--tim:#9cdcfe;
--ok:#4ec9b0;--inf:#4fc1ff;--warn:#dcdcaa;--err:#f14c4c;
--tag:#569cd6;--att:#9cdcfe;--val:#ce9178;--cmt:#6a9955;
--key:#9cdcfe;--str:#ce9178;--num:#b5cea8;--lit:#569cd6;--pun:#808080;--flag:#c586c0}
:root[data-theme="one-dark-pro"]{--tbsh:#00000055 0 3px 7px;
--bg:#282c34;--fg:#abb2bf;--mut:#5c6370;--rule:#3b4048;--pan:#2c313a;--brd:#3e4451;
--hdr:#61afef;--lbl:#c678dd;--hn:#c678dd;--hv:#98c379;
--url:#61afef;--mth:#56b6c2;--tim:#56b6c2;
--ok:#98c379;--inf:#61afef;--warn:#e5c07b;--err:#e06c75;
--tag:#e06c75;--att:#d19a66;--val:#98c379;--cmt:#5c6370;
--key:#e06c75;--str:#98c379;--num:#d19a66;--lit:#c678dd;--pun:#abb2bf;--flag:#c678dd}
:root[data-theme="vim-light-hard"]{--tbsh:#00000033 0 1px 3px;
--bg:#f9f5d7;--fg:#3c3836;--mut:#928374;--rule:#ebdbb2;--pan:#f2e5bc;--brd:#d5c4a1;
--hdr:#076678;--lbl:#8f3f71;--hn:#8f3f71;--hv:#79740e;
--url:#076678;--mth:#427b58;--tim:#7c6f64;
--ok:#79740e;--inf:#076678;--warn:#b57614;--err:#9d0006;
--tag:#427b58;--att:#b57614;--val:#79740e;--cmt:#928374;
--key:#689d6a;--str:#79740e;--num:#8f3f71;--lit:#9d0006;--pun:#7c6f64;--flag:#8f3f71}
:root[data-theme="electron"]{--tbsh:#00000055 0 3px 7px;
--bg:#212836;--fg:#97a7c8;--mut:#506686;--rule:#2c3446;--pan:#1a1f2e;--brd:#2f394d;
--hdr:#4ff2f8;--lbl:#e95293;--hn:#e95293;--hv:#f6f6f5;
--url:#4ff2f8;--mth:#7cafc2;--tim:#58b4ff;
--ok:#7cafc2;--inf:#58b4ff;--warn:#eab780;--err:#e76572;
--tag:#e76572;--att:#eab780;--val:#f6f6f5;--cmt:#506686;
--key:#b7c6da;--str:#f6f6f5;--num:#58b4ff;--lit:#ffe792;--pun:#97a7c8;--flag:#e95293}
:root[data-theme="catppuccin-latte"]{--tbsh:#00000033 0 1px 3px;
--bg:#eff1f5;--fg:#4c4f69;--mut:#8c8fa1;--rule:#dce0e8;--pan:#e6e9ef;--brd:#acb0be;
--hdr:#1e66f5;--lbl:#8839ef;--hn:#8839ef;--hv:#40a02b;
--url:#1e66f5;--mth:#209fb5;--tim:#6c6f85;
--ok:#40a02b;--inf:#1e66f5;--warn:#df8e1d;--err:#d20f39;
--tag:#d20f39;--att:#fe640b;--val:#40a02b;--cmt:#5c5f77;
--key:#5c5f77;--str:#40a02b;--num:#fe640b;--lit:#8839ef;--pun:#5c5f77;--flag:#8839ef}
:root[data-theme="vim-deep-dark"]{--tbsh:#00000055 0 3px 7px;
--bg:#1d2021;--fg:#abb2bf;--mut:#616380;--rule:#32363a;--pan:#24282a;--brd:#3a3f44;
--hdr:#61afef;--lbl:#c678dd;--hn:#c678dd;--hv:#98c379;
--url:#61afef;--mth:#98c379;--tim:#616380;
--ok:#98c379;--inf:#61afef;--warn:#ffa550;--err:#e06c75;
--tag:#e06c75;--att:#fcae5c;--val:#98c379;--cmt:#616380;
--key:#abb2bf;--str:#98c379;--num:#ffa550;--lit:#ffa550;--pun:#abb2bf;--flag:#c678dd}
:root[data-theme="base4tone-classic-l-light"]{--tbsh:#00000033 0 1px 3px;
--bg:#e8eeed;--fg:#001a16;--mut:#829b98;--rule:#d3dedd;--pan:#f6f9f8;--brd:#b0bfbd;
--hdr:#1a68e6;--lbl:#6e5fe3;--hn:#6e5fe3;--hv:#0d9c89;
--url:#1a68e6;--mth:#0c971c;--tim:#829b98;
--ok:#0c971c;--inf:#1a68e6;--warn:#a06800;--err:#c0392b;
--tag:#6e5fe3;--att:#1a68e6;--val:#0d9c89;--cmt:#829b98;
--key:#1a68e6;--str:#0d9c89;--num:#1b2221;--lit:#495b58;--pun:#99adab;--flag:#6e5fe3}
:root[data-theme="black"]{--tbsh:#00000055 0 3px 7px;
--bg:#000;--fg:#bfd4e1;--mut:#729098;--rule:#222;--pan:#0d0d0d;--brd:#2a2a2a;
--hdr:#63b0c6;--lbl:#e9aeba;--hn:#e9aeba;--hv:#cee397;
--url:#63b0c6;--mth:#cee397;--tim:#729098;
--ok:#cee397;--inf:#63b0c6;--warn:#e9ca5c;--err:#e9aeba;
--tag:#e9ca5c;--att:#63b0c6;--val:#cee397;--cmt:#729098;
--key:#63b0c6;--str:#cee397;--num:#b5cea8;--lit:#e9ca5c;--pun:#d4d4d4;--flag:#e9aeba}
:root[data-theme="code-plus-dark-brown"]{--tbsh:#00000055 0 3px 7px;
--bg:#180f08;--fg:#fcfaf6;--mut:#9a8b7c;--rule:#3a2a18;--pan:#362412;--brd:#4a3520;
--hdr:#98d4dc;--lbl:#c28e60;--hn:#c28e60;--hv:#d2d8d8;
--url:#98d4dc;--mth:#f4e286;--tim:#b2a8b4;
--ok:#a8d48c;--inf:#98d4dc;--warn:#ecd2b4;--err:#e0806c;
--tag:#98d4dc;--att:#c28e60;--val:#d2d8d8;--cmt:#9a8b7c;
--key:#c28e60;--str:#d2d8d8;--num:#ecd2b4;--lit:#ecd2b4;--pun:#00b4d6;--flag:#c28e60}
:root[data-theme="tranquility-base-light"]{--tbsh:#00000033 0 1px 3px;
--bg:#c4c4c4;--fg:#000;--mut:#5a5a5a;--rule:#b0b0b0;--pan:#bababa;--brd:#8f8f8f;
--hdr:#000066;--lbl:#606;--hn:#606;--hv:#600000;
--url:#006bb3;--mth:#006bb3;--tim:#5a5a5a;
--ok:#006400;--inf:#006bb3;--warn:#a1560c;--err:#8b0000;
--tag:#000066;--att:#606;--val:#600000;--cmt:#a1560c;
--key:#000066;--str:#600000;--num:#006bb3;--lit:#006bb3;--pun:#000;--flag:#606}
:root[data-theme="autolisp"]{--tbsh:#00000033 0 1px 3px;
--bg:#ebebeb;--fg:#000;--mut:#777;--rule:#d8d8d8;--pan:#e0e0e0;--brd:#bdbdbd;
--hdr:#4b83cd;--lbl:#9611b1;--hn:#7a3e9d;--hv:#f109d2;
--url:#4b83cd;--mth:#288828;--tim:#777;
--ok:#288828;--inf:#4b83cd;--warn:#ab6526;--err:#c00000;
--tag:#4b83cd;--att:#ab6526;--val:#f109d2;--cmt:#9611b1;
--key:#ab6526;--str:#f109d2;--num:#288828;--lit:#0011ff;--pun:#777;--flag:#9611b1}

:root[data-theme="kary-pro-dark"]{--tbsh:#00000055 0 3px 7px;
--bg:#1a1a1a;--fg:#909090;--mut:#6e6e6e;--rule:#282828;--pan:#202020;--brd:#282828;
--hdr:#cb4718;--lbl:#b98eb2;--hn:#b98eb2;--hv:#7da76f;
--url:#819dc2;--mth:#bc9550;--tim:#819dc2;
--ok:#7da76f;--inf:#819dc2;--warn:#bc9550;--err:#d38569;
--tag:#b98eb2;--att:#819dc2;--val:#7da76f;--cmt:#888888;
--key:#d38569;--str:#7da76f;--num:#819dc2;--lit:#7da76f;--pun:#909090;--flag:#b98eb2}
:root[data-theme="larimar-dark"]{--tbsh:#00000055 0 3px 7px;
--bg:#1f1f1f;--fg:#fff;--mut:#8a8a8a;--rule:#333;--pan:#141414;--brd:#3c3c3c;
--hdr:#4fc1ff;--lbl:#c586c0;--hn:#9cdcfe;--hv:#ce9178;
--url:#4fc1ff;--mth:#4ec9b0;--tim:#9cdcfe;
--ok:#4ec9b0;--inf:#4fc1ff;--warn:#d7ba7d;--err:#f44747;
--tag:#569cd6;--att:#9cdcfe;--val:#ce9178;--cmt:#6a9955;
--key:#9cdcfe;--str:#ce9178;--num:#b5cea8;--lit:#569cd6;--pun:#d4d4d4;--flag:#c586c0}
:root[data-theme="linux-flat-dark-ai"]{--tbsh:#00000055 0 3px 7px;
--bg:#1f2937;--fg:#b2b2b2;--mut:#6e737c;--rule:#374151;--pan:#26313f;--brd:#374151;
--hdr:#75b0ca;--lbl:#9e85b2;--hn:#75b0ca;--hv:#d97e7e;
--url:#75b0ca;--mth:#8fc182;--tim:#75b0ca;
--ok:#8fc182;--inf:#75b0ca;--warn:#c8a45c;--err:#d97e7e;
--tag:#9e85b2;--att:#75b0ca;--val:#d97e7e;--cmt:#6e737c;
--key:#75b0ca;--str:#d97e7e;--num:#9e85b2;--lit:#9e85b2;--pun:#b2b2b2;--flag:#9e85b2}
:root[data-theme="powershell-ise"]{--tbsh:#00000033 0 1px 3px;
--bg:#fff;--fg:#000;--mut:#767676;--rule:#e5e5e5;--pan:#f3f3f3;--brd:#d4d4d4;
--hdr:#00f;--lbl:#7a3e9d;--hn:#00008b;--hv:#8b0000;
--url:#00f;--mth:#006400;--tim:#a9a9a9;
--ok:#006400;--inf:#00f;--warn:#b5670f;--err:#660000;
--tag:#00008b;--att:#ff4500;--val:#8b0000;--cmt:#006400;
--key:#ff4500;--str:#8b0000;--num:#800080;--lit:#008080;--pun:#000;--flag:#7a3e9d}
:root[data-theme="larimar-light"]{--tbsh:#00000033 0 1px 3px;
--bg:#fff;--fg:#000;--mut:#696969;--rule:#f0f0f0;--pan:#f3f2f1;--brd:#d9d9d9;
--hdr:#1e5dba;--lbl:#af00db;--hn:#001080;--hv:#a31515;
--url:#00f;--mth:#098658;--tim:#0070c1;
--ok:#098658;--inf:#1e5dba;--warn:#795e26;--err:#cd3131;
--tag:#800000;--att:#f00;--val:#a31515;--cmt:#008000;
--key:#001080;--str:#a31515;--num:#098658;--lit:#00f;--pun:#000;--flag:#af00db}
:root[data-theme="linux-flat-light-natur"]{--tbsh:#00000033 0 1px 3px;
--bg:#e6e1d9;--fg:#3b3a37;--mut:#969b9b;--rule:#d3ccc0;--pan:#dcd6cc;--brd:#c8c1b5;
--hdr:#0066cc;--lbl:#881391;--hn:#0066cc;--hv:#af1212;
--url:#0066cc;--mth:#007700;--tim:#0000bb;
--ok:#007700;--inf:#0066cc;--warn:#8a5a00;--err:#af1212;
--tag:#881391;--att:#0066cc;--val:#af1212;--cmt:#969b9b;
--key:#0066cc;--str:#af1212;--num:#881391;--lit:#881391;--pun:#0000bb;--flag:#881391}
""";

    /// <summary>
    /// Icon rules. The four assets are applied as masks tinted by <c>background-color</c>, so each one
    /// serves both themes and picks up the hover colour — a background image could do neither.
    /// </summary>
    private static readonly string IconCss =
        // Shared box + mask plumbing for every icon on the page. The tree toggle (.tw) is a real element
        // rather than a ::before, so it can sit AFTER the node's indent text instead of in a left gutter.
        ".i-copy::before,.i-save::before,.i-open::before,.i-expand::before,.i-collapse::before,.tw," +
        "details.bk>summary::before,details.pn>summary::before,details.ac>summary::before{" +
        // 13px against a 13-unit viewBox, so one unit is one device pixel and the icons' geometry can
        // stay on pixel boundaries — see LogHtmlIcons for why the size has to be odd. It also
        // leaves the payload tree's 2ch indent step (15.6px at 13px Cascadia) 2.6px of slack, where 15px
        // had 0.6px and 16px had none at all.
        "content:\"\";display:inline-block;width:13px;height:13px;vertical-align:-2px;" +
        "background-color:var(--mut);" +
        "-webkit-mask-repeat:no-repeat;mask-repeat:no-repeat;" +
        "-webkit-mask-position:left center;mask-position:left center;" +
        "-webkit-mask-size:13px 13px;mask-size:13px 13px}" +

        // "[-]" when a section is open, "[+]" when it is closed — actions, blocks, panels and tree
        // nodes alike, so one glyph pair means the same thing at every level of the page.
        "details.nd[open]>summary>.tw,details.bk[open]>summary::before,details.pn[open]>summary::before," +
        "details.ac[open]>summary::before{" + Mask(LogHtmlIcons.Collapse) + "}" +
        "details.nd:not([open])>summary>.tw,details.bk:not([open])>summary::before," +
        "details.pn:not([open])>summary::before,details.ac:not([open])>summary::before{" +
        Mask(LogHtmlIcons.Expand) + "}" +

        // The toggle occupies exactly the two-space indent step, so a node's tokens line up with the
        // tokens of its unfolded leaf siblings (which get the same 2ch as padding).
        // The toggle's box is 2ch because that is the tree's indent step, but a mask is painted inside
        // its element's box, so a 15px mask in a 2ch slot is clipped on the right the moment 2ch is
        // under 15px — which is every font narrower than 0.577em, and was every font at 16px. "contain"
        // makes the mask the smaller of the two instead: full size on a normal mono, scaled down (and
        // therefore a little softer, the accepted cost) on a narrow one, never cut off.
        ".tw{width:2ch;cursor:pointer;-webkit-mask-size:contain;mask-size:contain}" +
        "details.bk>summary::before,details.pn>summary::before,details.ac>summary::before{margin-right:5px}" +
        "details.nd>summary:hover>.tw,details.bk>summary:hover::before," +
        "details.pn>summary:hover::before,details.ac>summary:hover::before{background-color:var(--fg)}" +

        ".i-copy::before{" + Mask(LogHtmlIcons.Copy) + "}" +
        ".i-save::before{" + Mask(LogHtmlIcons.Save) + "}" +
        ".i-open::before{" + Mask(LogHtmlIcons.OpenExternal) + "}" +
        ".i-expand::before{" + Mask(LogHtmlIcons.Expand) + "}" +
        ".i-collapse::before{" + Mask(LogHtmlIcons.Collapse) + "}" +
        ".hc::before{margin:0 auto;display:block}" +
        ".cp:hover::before,.tbtn:hover::before,.hc:hover::before{background-color:var(--fg)}" +
        ".tbtn::before{background-color:var(--fg)}";

    private static string Mask(string dataUri) =>
        $"-webkit-mask-image:url({dataUri});mask-image:url({dataUri})";

    /// <summary>The complete stylesheet. Declared last so every part above is already assigned.</summary>
    internal static readonly string Css = BaseCss + ThemeCss + IconCss;

    private static readonly (string Value, string Label, string Group)[] UnsortedThemes =
    [
        ("vscode-dark", "VS Code Dark+", "Dark"),
        ("kary-pro-dark", "Kary Pro Colors Dark", "Dark"),
        ("larimar-dark", "Larimar Dark", "Dark"),
        ("linux-flat-dark-ai", "Linux Terminal Flat Dark AI", "Dark"),
        ("one-dark-pro", "One Dark Pro", "Dark"),
        ("electron", "Electron", "Dark"),
        ("vim-deep-dark", "Vim Deep Dark", "Dark"),
        ("black", "Black", "Dark"),
        ("code-plus-dark-brown", "Code+ Dark Brown", "Dark"),

        ("vscode-light", "VS Code Light+", "Light"),
        ("powershell-ise", "PowerShell ISE", "Light"),
        ("larimar-light", "Larimar Light", "Light"),
        ("linux-flat-light-natur", "Linux Terminal Flat Light Natur", "Light"),
        ("catppuccin-latte", "Catppuccin Latte (alt)", "Light"),
        ("vim-light-hard", "Vim Light Hard", "Light"),
        ("tranquility-base-light", "Tranquility Base Light", "Light"),
        ("autolisp", "AutoLISP", "Light"),
        ("base4tone-classic-l-light", "Base4Tone Classic L Light", "Light")
    ];

    /// <summary>
    /// Picker entries in menu order: Auto first and ungrouped, then Dark, then Light, each group
    /// alphabetical. Grouped entries are rendered as <c>&lt;optgroup&gt;</c>, which is what draws the
    /// separator. Sorted in code so a new palette needs no hand-positioning.
    /// </summary>
    internal static readonly (string Value, string Label, string Group)[] Themes =
    [
        ("", "Auto (system)", null),
        .. UnsortedThemes
            .OrderBy(t => t.Group, StringComparer.OrdinalIgnoreCase)
            .ThenBy(t => t.Label, StringComparer.OrdinalIgnoreCase)
    ];

    /// <summary>
    /// Monospace choices. <c>Stack</c> is assigned to <c>--mono</c>; a non-empty <c>Href</c> marks a web
    /// font whose stylesheet is fetched <b>only</b> when that entry is selected.
    /// </summary>
    /// <remarks>
    /// The native entries need no network at all, which is why one of them is the default: picking a
    /// web font is very nearly the only thing on this page that makes it reach outside itself, and that
    /// has to be the viewer's explicit choice rather than a cost every page load pays. (The one
    /// exception is the Persian face in <see cref="BaseCss"/>, which a capture containing no Persian
    /// never fetches.)
    /// <para>
    /// <b>An entry with an empty <c>Href</c> is local-only, and three of them are that way for a
    /// licensing reason rather than a technical one.</b> <c>Operator Mono</c> (Hoefler&amp;Co, sold and
    /// served only from a cloud.typography account keyed to a domain), <c>Monaco</c> (Apple's, ships
    /// with macOS) and <c>Everson Mono</c> (Evertype shareware) are all rehosted by at least one
    /// third-party font aggregator, with working CORS — so wiring them would *function*. It would also
    /// be hotlinking commercial fonts from a host nobody licensed to redistribute them, which is not a
    /// thing to do from a company codebase. They stay on the same terms as Fantasque Sans Mono: applied
    /// if the viewer has them installed, falling through to the rest of the stack if not.
    /// <para>
    /// The two that were nearly mis-shelved here are worth naming, because both look unavailable and
    /// are not. <c>Input Mono</c> is served from the designer's own site with <c>Access-Control-Allow-Origin</c>
    /// on its <c>.woff</c> files, and <c>Liberation Mono</c> is open-licensed (OFL/GPL+FE), so a rehost
    /// of it raises uptime questions rather than permission ones. Both are wired as web fonts above.
    /// </para>
    /// </para>
    /// </remarks>
    /// <summary>The entry selected when nothing is stored, and the stack the page starts in.</summary>
    internal const string DefaultFont = "cascadia-code";

    private static readonly (string Value, string Label, string Stack, string Href)[] UnsortedFonts =
    [
        // Applied if the viewer has them, ignored if not — no href, so no network either way. Two
        // kinds sit here: the faces a Windows or Mac install already ships, and the ones with no CDN
        // stylesheet that exists to be linked. The second kind is a deliberate choice over shipping a
        // URL that 404s — see the remarks on this field for which is which and why.
        ("cascadia-code", "Cascadia Code", "\"Cascadia Code\",Consolas,monospace", ""),
        ("consolas", "Consolas", "Consolas,monospace", ""),
        ("lucida", "Lucida Console", "\"Lucida Console\",Consolas,monospace", ""),
        ("monaco", "Monaco (local)", "Monaco,Consolas,monospace", ""),
        ("fantasque", "Fantasque Sans Mono (local)", "\"Fantasque Sans Mono\",monospace", ""),
        ("everson", "Everson Mono (local)", "\"Everson Mono\",monospace", ""),
        ("operator", "Operator Mono (local)", "\"Operator Mono\",\"Operator Mono Book\",monospace", ""),

        // Fetched on selection only. Every href below was confirmed to return 200 and to name the
        // family the stack asks for — a stylesheet that loads but declares a different family is the
        // failure this list is most likely to grow, and it looks identical to a font not being installed.
        ("comic-mono", "Comic Mono (web)", "\"Comic Mono\",monospace",
            "https://cdn.jsdelivr.net/npm/@fontsource/comic-mono/index.css"),
        ("courier-prime", "Courier Prime (web)", "\"Courier Prime\",\"Courier New\",monospace",
            "https://fonts.googleapis.com/css2?family=Courier+Prime:wght@400;700&display=swap"),
        ("cousine", "Cousine (web)", "Cousine,\"Liberation Mono\",\"Courier New\",monospace",
            "https://fonts.googleapis.com/css2?family=Cousine:wght@400;700&display=swap"),
        // Google Fonts still serves Droid Sans Mono at v21 despite the family being retired from the
        // catalogue, and at one weight only — hence no wght axis on this URL.
        ("droid", "Droid Sans Mono (web)", "\"Droid Sans Mono\",monospace",
            "https://fonts.googleapis.com/css2?family=Droid+Sans+Mono&display=swap"),
        ("google-sans-code", "Google Sans Code (web)", "\"Google Sans Code\",monospace",
            "https://fonts.googleapis.com/css2?family=Google+Sans+Code:wght@400;700&display=swap"),
        ("jetbrains", "JetBrains Mono (web)", "\"JetBrains Mono\",monospace",
            "https://fonts.googleapis.com/css2?family=JetBrains+Mono:wght@400;700&display=swap"),
        ("plex", "IBM Plex Mono (web)", "\"IBM Plex Mono\",monospace",
            "https://fonts.googleapis.com/css2?family=IBM+Plex+Mono:wght@400;700&display=swap"),
        // Recursive is one variable family covering sans and mono; MONO,wght@1,400 pins the monospace
        // end of that axis. Drop the axis and the picker would quietly serve a proportional face.
        ("recursive", "Recursive Mono (web)", "Recursive,monospace",
            "https://fonts.googleapis.com/css2?family=Recursive:MONO,wght@1,400;1,700&display=swap"),
        ("roboto", "Roboto Mono (web)", "\"Roboto Mono\",monospace",
            "https://fonts.googleapis.com/css2?family=Roboto+Mono:wght@400;700&display=swap"),
        ("source", "Source Code Pro (web)", "\"Source Code Pro\",monospace",
            "https://fonts.googleapis.com/css2?family=Source+Code+Pro:wght@400;700&display=swap"),

        // Not on Google Fonts. Both stylesheets use relative font URLs that resolve correctly from
        // jsDelivr, and the family names really are "Hack" and "Comic Mono".
        ("hack", "Hack (web)", "Hack,monospace",
            "https://cdn.jsdelivr.net/npm/hack-font@3.3.0/build/web/hack.css"),

        // Served by the designer's own site rather than a CDN, and the .woff files answer with
        // "Access-Control-Allow-Origin: *" — which is the part that decides it, since a stylesheet
        // loads cross-origin but a webfont without CORS does not. The .ttf alternatives in that sheet
        // send no such header; the .woff is listed first and is universally supported, so it wins.
        // 78 KB of CSS declaring 177 faces across the whole Input family, of which this stack uses one.
        ("input", "Input Mono (web)", "\"Input Mono\",monospace",
            "https://input.djr.com/css/fonts.css"),

        // Liberation is open-licensed (OFL/GPL+FE), so a third-party rehost is a question of uptime
        // rather than of permission — which is why it is wired here and its metric-compatible Croscore
        // twin Cousine still leads the fallback. The same host also serves Operator Mono, Monaco and
        // Everson Mono; those three stay local-only because they are commercial or proprietary and
        // nobody licensed that host to redistribute them.
        ("liberation", "Liberation Mono (web)", "\"Liberation Mono\",Cousine,monospace",
            "https://fonts.cdnfonts.com/css/liberation-mono")
    ];

    /// <summary>
    /// Menu order: alphabetical by label. Sorted in code rather than by hand so a font added to the
    /// list above lands in the right place without anyone having to reposition it.
    /// </summary>
    internal static readonly (string Value, string Label, string Stack, string Href)[] Fonts =
        [.. UnsortedFonts.OrderBy(f => f.Label, StringComparer.OrdinalIgnoreCase)];
}
