namespace RestApiCommunication.LogViewer;

/// <summary>
/// The page's icons, as base64 <c>data:</c> URIs.
/// </summary>
/// <remarks>
/// Embedded rather than drawn with a font glyph (the earlier ▾/▸) so the affordance looks identical
/// everywhere: a glyph depends on what the viewer has installed, and the box-drawing and geometric
/// ranges are exactly where monospace fallbacks differ most.
/// <para>
/// Each SVG here except <see cref="Favicon"/> — which the browser chrome draws, out of reach of our
/// CSS — is drawn in solid black and applied as a CSS <b>mask</b>, not a background image. Only the
/// alpha channel matters, so one asset serves both themes and the colour comes from
/// <c>background-color</c> — which is how these follow <c>var(--mut)</c> and brighten to
/// <c>var(--fg)</c> on hover. A background image could do neither.
/// </para>
/// <para>Regenerate with <c>.tools</c>-free scratch scripts if the shapes change; the SVG sources are
/// short enough to read straight out of the base64.</para>
/// </remarks>
internal static class LogHtmlIcons
{
    /// <summary>A bordered "[+]" box — shown on a collapsed section.</summary>
    /// <remarks>
    /// <b>Every edge lands on a pixel boundary, which is what keeps it crisp.</b> All five masks here
    /// are drawn on a 13-unit viewBox and rendered at 13px, so one unit is exactly one device pixel and
    /// the geometry can be reasoned about in pixels. The originals could not: a 12-unit box at
    /// <c>x=0.6</c> with <c>stroke-width=1.2</c>, and a 14-unit box scaled down to 12px, both put every
    /// stroke across two columns to be antialiased over both. Every straight run is a 1px stroke whose
    /// centreline sits on a half unit (<c>x.5</c>), so it fills one whole column or row.
    /// <para>
    /// <b>The size has to be odd.</b> A thin cross must be <i>centred</i> as well as crisp, and the
    /// centre of an even-sized box is a whole unit — where a 1px mark cannot sit, because a 1px mark's
    /// own centre is always a half unit. At 16 the nearest crisp position is half a pixel low and to the
    /// right, which is exactly how it looked. 13 puts the centre on <c>6.5</c>, where a crisp 1px stroke
    /// goes: thin, crisp and centred, all three. 15 works for the same reason and was the size before
    /// this one; 13 was chosen over it because the payload tree indents by two characters, and an icon
    /// that nearly fills that step leaves no room to breathe — 13px keeps 2.6px of it, against 0.6px at
    /// 15px and none at 16px.
    /// </para>
    /// <para>
    /// Diagonals — the save arrowhead, the open-external stroke — cannot be pixel-aligned at all and are
    /// antialiased as they should be. What matters is that the straight runs around them are not.
    /// </para>
    /// <para>
    /// <c>shape-rendering</c> is left alone on purpose — <c>crispEdges</c> would sharpen the straight
    /// runs this geometry already fixed, and stair-step the rounded corners in exchange.
    /// </para>
    /// </remarks>
    internal const string Expand = "data:image/svg+xml;base64,PHN2ZyB4bWxucz0iaHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmciIHZpZXdCb3g9IjAgMCAxMyAxMyIgZmlsbD0ibm9uZSIgc3Ryb2tlPSIjMDAwIiBzdHJva2Utd2lkdGg9IjEiIHN0cm9rZS1saW5lY2FwPSJyb3VuZCIgc3Ryb2tlLWxpbmVqb2luPSJyb3VuZCI+PHJlY3QgeD0iMC41IiB5PSIwLjUiIHdpZHRoPSIxMiIgaGVpZ2h0PSIxMiIgcng9IjIuNSIvPjxwYXRoIGQ9Ik02LjUgM3Y3TTMgNi41aDciLz48L3N2Zz4=";

    /// <summary>A bordered "[-]" box — shown on an expanded section.</summary>
    internal const string Collapse = "data:image/svg+xml;base64,PHN2ZyB4bWxucz0iaHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmciIHZpZXdCb3g9IjAgMCAxMyAxMyIgZmlsbD0ibm9uZSIgc3Ryb2tlPSIjMDAwIiBzdHJva2Utd2lkdGg9IjEiIHN0cm9rZS1saW5lY2FwPSJyb3VuZCIgc3Ryb2tlLWxpbmVqb2luPSJyb3VuZCI+PHJlY3QgeD0iMC41IiB5PSIwLjUiIHdpZHRoPSIxMiIgaGVpZ2h0PSIxMiIgcng9IjIuNSIvPjxwYXRoIGQ9Ik0zIDYuNWg3Ii8+PC9zdmc+";

    internal const string Copy = "data:image/svg+xml;base64,PHN2ZyB4bWxucz0iaHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmciIHZpZXdCb3g9IjAgMCAxMyAxMyIgZmlsbD0ibm9uZSIgc3Ryb2tlPSIjMDAwIiBzdHJva2Utd2lkdGg9IjEiIHN0cm9rZS1saW5lY2FwPSJyb3VuZCIgc3Ryb2tlLWxpbmVqb2luPSJyb3VuZCI+PHJlY3QgeD0iNC41IiB5PSIxLjUiIHdpZHRoPSI3IiBoZWlnaHQ9IjkiIHJ4PSIxLjUiLz48cGF0aCBkPSJNOC41IDExLjVIM2ExLjUgMS41IDAgMCAxLTEuNS0xLjVWNC41Ii8+PC9zdmc+";

    internal const string Save = "data:image/svg+xml;base64,PHN2ZyB4bWxucz0iaHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmciIHZpZXdCb3g9IjAgMCAxMyAxMyIgZmlsbD0ibm9uZSIgc3Ryb2tlPSIjMDAwIiBzdHJva2Utd2lkdGg9IjEiIHN0cm9rZS1saW5lY2FwPSJyb3VuZCIgc3Ryb2tlLWxpbmVqb2luPSJyb3VuZCI+PHBhdGggZD0iTTYuNSAydjYiLz48cGF0aCBkPSJNMy41IDUuNSA2LjUgOC41IDkuNSA1LjUiLz48cGF0aCBkPSJNMi41IDkuNXYxYTEgMSAwIDAgMCAxIDFoNmExIDEgMCAwIDAgMS0xdi0xIi8+PC9zdmc+";

    /// <summary>
    /// The page's <c>&lt;link rel="icon"&gt;</c>: a white "log" on a black square.
    /// </summary>
    /// <remarks>
    /// The one icon here that is <b>not</b> a mask — a favicon is drawn by the browser chrome, which
    /// applies no CSS of ours, so it carries its own colours. Black is deliberate rather than
    /// theme-aware: a tab strip is its own surface, and a fixed square stays findable whichever theme
    /// the page itself is showing.
    /// <para>
    /// <b>The letters are rectangles on a 16×16 grid, not a <c>&lt;text&gt;</c> element</b> — that is what
    /// makes them sharp. A favicon is rasterized at 16px, where one grid cell is exactly one device
    /// pixel: every edge lands on a pixel boundary and nothing is blurred across two. Glyphs from a
    /// font cannot, whatever the family — their outlines fall between pixels at that size — and the
    /// <c>textLength</c> that kept them inside the square distorted the shapes on top of it.
    /// <c>shape-rendering="crispEdges"</c> tells the rasterizer not to soften the cells back — carried
    /// on the two letter groups rather than on the root, because the rounded background needs exactly
    /// the antialiasing the letters are refusing and a hard-edged arc rasterizes as a staircase.
    /// </para>
    /// <para>
    /// Antialiasing is then <b>drawn rather than computed</b>: a grey layer under the white one fills
    /// the ten cells where a round stroke or a turn would only partly cover its pixel — the bowl
    /// corners of "o" and "g", both ends of the tail, and the foot of the "l" — so the curves read as
    /// curves and the corners stop looking mitred. Grey is placed by hand precisely because the
    /// rasterizer has been told not to invent any: an antialiaser working from an outline softens
    /// every edge, the vertical stems included, which is the blur being avoided.
    /// <para>
    /// The one corner deliberately left square is the "g" bowl meeting its stem (row 11, col 14):
    /// greying it notches the join and the bowl reads as detached from the tail.
    /// </para>
    /// </para>
    /// <para>
    /// <b>A period leads the word, which sits one cell further right than it used to.</b> The dot is a
    /// single cell on the baseline (row 11) — all a period is at this size — with one blank cell between
    /// it and the "l", and the row now carries a one-cell margin at each end instead of two on the right.
    /// </para>
    /// <para>
    /// <b>The black square is rounded by <c>rx="12"</c></b>: 12 units is 3 device pixels at the 16px a
    /// favicon is drawn at, and it lands on the 4-unit grid like every other coordinate here. Nothing is
    /// clipped by it — the cell reaching furthest into a corner is the grey end of the "g" tail, whose
    /// outer corner sits 11.3 units from the arc's centre against a radius of 12.
    /// </para>
    /// <para>
    /// Regenerate by editing the bitmap rather than these coordinates: '#' is a white cell, '+' a grey
    /// one, each 4 units square, horizontal runs merged into one rect.
    /// <code>
    ///  0 ................
    ///  1 ................
    ///  2 ...#............
    ///  3 ...#............
    ///  4 ...#............
    ///  5 ...#............
    ///  6 ...#..+##+.+##+.
    ///  7 ...#..#..#.#..#.
    ///  8 ...#..#..#.#..#.
    ///  9 ...#..#..#.#..#.
    /// 10 ...#..#..#.#..#.
    /// 11 .#.#+.+##+.+###.
    /// 12 ..............#.
    /// 13 ..............#.
    /// 14 ..........+###+.
    /// 15 ................
    /// </code>
    /// </para>
    /// </remarks>
    internal const string Favicon = "data:image/svg+xml;base64,PHN2ZyB4bWxucz0iaHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmciIHZpZXdCb3g9IjAgMCA2NCA2NCI+PHJlY3Qgd2lkdGg9IjY0IiBoZWlnaHQ9IjY0IiByeD0iMTIiIGZpbGw9IiMwMDAiLz48ZyBzaGFwZS1yZW5kZXJpbmc9ImNyaXNwRWRnZXMiIGZpbGw9IiM2ZTZlNmUiPjxyZWN0IHg9IjI0IiB5PSIyNCIgd2lkdGg9IjQiIGhlaWdodD0iNCIvPjxyZWN0IHg9IjM2IiB5PSIyNCIgd2lkdGg9IjQiIGhlaWdodD0iNCIvPjxyZWN0IHg9IjQ0IiB5PSIyNCIgd2lkdGg9IjQiIGhlaWdodD0iNCIvPjxyZWN0IHg9IjU2IiB5PSIyNCIgd2lkdGg9IjQiIGhlaWdodD0iNCIvPjxyZWN0IHg9IjE2IiB5PSI0NCIgd2lkdGg9IjQiIGhlaWdodD0iNCIvPjxyZWN0IHg9IjI0IiB5PSI0NCIgd2lkdGg9IjQiIGhlaWdodD0iNCIvPjxyZWN0IHg9IjM2IiB5PSI0NCIgd2lkdGg9IjQiIGhlaWdodD0iNCIvPjxyZWN0IHg9IjQ0IiB5PSI0NCIgd2lkdGg9IjQiIGhlaWdodD0iNCIvPjxyZWN0IHg9IjQwIiB5PSI1NiIgd2lkdGg9IjQiIGhlaWdodD0iNCIvPjxyZWN0IHg9IjU2IiB5PSI1NiIgd2lkdGg9IjQiIGhlaWdodD0iNCIvPjwvZz48ZyBzaGFwZS1yZW5kZXJpbmc9ImNyaXNwRWRnZXMiIGZpbGw9IiNmZmYiPjxyZWN0IHg9IjEyIiB5PSI4IiB3aWR0aD0iNCIgaGVpZ2h0PSI0Ii8+PHJlY3QgeD0iMTIiIHk9IjEyIiB3aWR0aD0iNCIgaGVpZ2h0PSI0Ii8+PHJlY3QgeD0iMTIiIHk9IjE2IiB3aWR0aD0iNCIgaGVpZ2h0PSI0Ii8+PHJlY3QgeD0iMTIiIHk9IjIwIiB3aWR0aD0iNCIgaGVpZ2h0PSI0Ii8+PHJlY3QgeD0iMTIiIHk9IjI0IiB3aWR0aD0iNCIgaGVpZ2h0PSI0Ii8+PHJlY3QgeD0iMjgiIHk9IjI0IiB3aWR0aD0iOCIgaGVpZ2h0PSI0Ii8+PHJlY3QgeD0iNDgiIHk9IjI0IiB3aWR0aD0iOCIgaGVpZ2h0PSI0Ii8+PHJlY3QgeD0iMTIiIHk9IjI4IiB3aWR0aD0iNCIgaGVpZ2h0PSI0Ii8+PHJlY3QgeD0iMjQiIHk9IjI4IiB3aWR0aD0iNCIgaGVpZ2h0PSI0Ii8+PHJlY3QgeD0iMzYiIHk9IjI4IiB3aWR0aD0iNCIgaGVpZ2h0PSI0Ii8+PHJlY3QgeD0iNDQiIHk9IjI4IiB3aWR0aD0iNCIgaGVpZ2h0PSI0Ii8+PHJlY3QgeD0iNTYiIHk9IjI4IiB3aWR0aD0iNCIgaGVpZ2h0PSI0Ii8+PHJlY3QgeD0iMTIiIHk9IjMyIiB3aWR0aD0iNCIgaGVpZ2h0PSI0Ii8+PHJlY3QgeD0iMjQiIHk9IjMyIiB3aWR0aD0iNCIgaGVpZ2h0PSI0Ii8+PHJlY3QgeD0iMzYiIHk9IjMyIiB3aWR0aD0iNCIgaGVpZ2h0PSI0Ii8+PHJlY3QgeD0iNDQiIHk9IjMyIiB3aWR0aD0iNCIgaGVpZ2h0PSI0Ii8+PHJlY3QgeD0iNTYiIHk9IjMyIiB3aWR0aD0iNCIgaGVpZ2h0PSI0Ii8+PHJlY3QgeD0iMTIiIHk9IjM2IiB3aWR0aD0iNCIgaGVpZ2h0PSI0Ii8+PHJlY3QgeD0iMjQiIHk9IjM2IiB3aWR0aD0iNCIgaGVpZ2h0PSI0Ii8+PHJlY3QgeD0iMzYiIHk9IjM2IiB3aWR0aD0iNCIgaGVpZ2h0PSI0Ii8+PHJlY3QgeD0iNDQiIHk9IjM2IiB3aWR0aD0iNCIgaGVpZ2h0PSI0Ii8+PHJlY3QgeD0iNTYiIHk9IjM2IiB3aWR0aD0iNCIgaGVpZ2h0PSI0Ii8+PHJlY3QgeD0iMTIiIHk9IjQwIiB3aWR0aD0iNCIgaGVpZ2h0PSI0Ii8+PHJlY3QgeD0iMjQiIHk9IjQwIiB3aWR0aD0iNCIgaGVpZ2h0PSI0Ii8+PHJlY3QgeD0iMzYiIHk9IjQwIiB3aWR0aD0iNCIgaGVpZ2h0PSI0Ii8+PHJlY3QgeD0iNDQiIHk9IjQwIiB3aWR0aD0iNCIgaGVpZ2h0PSI0Ii8+PHJlY3QgeD0iNTYiIHk9IjQwIiB3aWR0aD0iNCIgaGVpZ2h0PSI0Ii8+PHJlY3QgeD0iNCIgeT0iNDQiIHdpZHRoPSI0IiBoZWlnaHQ9IjQiLz48cmVjdCB4PSIxMiIgeT0iNDQiIHdpZHRoPSI0IiBoZWlnaHQ9IjQiLz48cmVjdCB4PSIyOCIgeT0iNDQiIHdpZHRoPSI4IiBoZWlnaHQ9IjQiLz48cmVjdCB4PSI0OCIgeT0iNDQiIHdpZHRoPSIxMiIgaGVpZ2h0PSI0Ii8+PHJlY3QgeD0iNTYiIHk9IjQ4IiB3aWR0aD0iNCIgaGVpZ2h0PSI0Ii8+PHJlY3QgeD0iNTYiIHk9IjUyIiB3aWR0aD0iNCIgaGVpZ2h0PSI0Ii8+PHJlY3QgeD0iNDQiIHk9IjU2IiB3aWR0aD0iMTIiIGhlaWdodD0iNCIvPjwvZz48L3N2Zz4=";

    /// <summary>Arrow leaving a frame — the "open in a new tab" affordance.</summary>
    internal const string OpenExternal = "data:image/svg+xml;base64,PHN2ZyB4bWxucz0iaHR0cDovL3d3dy53My5vcmcvMjAwMC9zdmciIHZpZXdCb3g9IjAgMCAxMyAxMyIgZmlsbD0ibm9uZSIgc3Ryb2tlPSIjMDAwIiBzdHJva2Utd2lkdGg9IjEiIHN0cm9rZS1saW5lY2FwPSJyb3VuZCIgc3Ryb2tlLWxpbmVqb2luPSJyb3VuZCI+PHBhdGggZD0iTTExLjUgOC41djEuNWExLjUgMS41IDAgMCAxLTEuNSAxLjVIM2ExLjUgMS41IDAgMCAxLTEuNS0xLjVWNGExLjUgMS41IDAgMCAxIDEuNS0xLjVoMiIvPjxwYXRoIGQ9Ik04LjUgMS41aDN2MyIvPjxwYXRoIGQ9Ik0xMS41IDEuNSA2IDciLz48L3N2Zz4=";
}
