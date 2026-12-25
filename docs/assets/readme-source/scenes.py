"""How it works: one issue on its way to a pull request, told in four scenes over a branch that comes back to main."""
import json

from kit import *  # noqa: F403

MARKS = json.loads((HERE / "marks.json").read_text())
LOOP, PART = 26.0, 6.5
ICONS = {
    "issue": '<circle cx="8" cy="8" r="6.2"/><circle cx="8" cy="8" r="1.5" fill="currentColor" stroke="none"/>',
    "tag": '<path d="M2.5 2.5h5l6 6-5 5-6-6z"/><circle cx="5.4" cy="5.4" r=".95" fill="currentColor" stroke="none"/>',
    "folder": '<path d="M1.8 4.2a1 1 0 0 1 1-1h3l1.4 1.6h6a1 1 0 0 1 1 1v6.4a1 1 0 0 1-1 1H2.8a1 1 0 0 1-1-1z"/>',
    "term": '<path d="M2.5 4.5l3.2 3.5-3.2 3.5M8 12h5.5"/>',
    "flask": '<path d="M6 1.8h4M6.6 1.8v4.4L3 12.6a1 1 0 0 0 .9 1.6h8.2a1 1 0 0 0 .9-1.6L9.4 6.2V1.8M4.8 10h6.4"/>',
    "lock": '<rect x="3.2" y="7.2" width="9.6" height="6.8" rx="1.4"/><path d="M5.4 7.2V5a2.6 2.6 0 0 1 5.2 0v2.2M8 10v1.6"/>',
    "shield": '<path d="M8 1.8l5 1.8v4c0 3.2-2.1 5.4-5 6.6-2.9-1.2-5-3.4-5-6.6v-4z"/>',
    "ruler": '<path d="M1.8 10.6l8.8-8.8 3.6 3.6-8.8 8.8zM4.6 7.8l1.5 1.5M7 5.4l1.5 1.5M9.4 3l1.5 1.5"/>',
    "eye": '<path d="M1.5 8S4 3.6 8 3.6 14.5 8 14.5 8 12 12.4 8 12.4 1.5 8 1.5 8z"/><circle cx="8" cy="8" r="2"/>',
    "commit": '<circle cx="8" cy="8" r="2.6"/><path d="M1.5 8h3.9M10.6 8h3.9"/>',
    "pr": '<circle cx="4" cy="3.4" r="1.6"/><circle cx="4" cy="12.6" r="1.6"/><circle cx="12" cy="12.6" r="1.6"/><path d="M4 5v6M12 11V7.2A2.2 2.2 0 0 0 9.8 5H8M9.6 3.4L8 5l1.6 1.6"/>',
    "loop": '<path d="M13 8a5 5 0 1 1-1.6-3.7M13.2 2.2v2.4h-2.4"/>',
    "moon": '<path d="M13.4 9.6A6 6 0 1 1 6.4 2.6a4.7 4.7 0 0 0 7 7z"/>',
    "funnel": '<path d="M2 3h12L9.4 8.4v4.4l-2.8 1.4V8.4z"/>',
    "tree": '<path d="M8 2v4M8 6L3.5 10M8 6l4.5 4M8 6v4"/><circle cx="3.5" cy="11.8" r="1.6"/><circle cx="8" cy="11.8" r="1.6"/><circle cx="12.5" cy="11.8" r="1.6"/>',
    "pen": '<path d="M10.8 2.6l2.6 2.6-7.6 7.6-3.3.7.7-3.3zM9.2 4.2l2.6 2.6"/>',
    "check": '<path d="M3 8.6l3.4 3.4L13 4.6"/>',
}


def icon(name, x, y, size=16, colour=DUST):
    return f'<svg x="{n(x)}" y="{n(y)}" width="{size}" height="{size}" viewBox="0 0 16 16" fill="none" stroke="{colour}" color="{colour}" stroke-width="1.4" stroke-linecap="round" stroke-linejoin="round">{ICONS[name]}</svg>'


def brand(name, x, y, size, colour=PAPER):
    mark = MARKS[name]
    inside = mark["raw"] if "raw" in mark else f'<path fill="{colour}" d="{mark["d"]}"/>'
    return f'<svg x="{n(x)}" y="{n(y)}" width="{size}" height="{size}" viewBox="{mark["view"]}">{inside}</svg>'


def chip(type_, words, x, y, colour, dot=True, size=13):
    """A small rounded label. Returns the drawing and its width."""
    long = type_.width(words, size, 500)
    lead = 24 if dot else 11
    wide = lead + long + 11
    body = f'<rect x="{n(x)}" y="{n(y)}" width="{n(wide)}" height="24" rx="12" fill="{colour}" fill-opacity=".13" stroke="{colour}" stroke-opacity=".5"/>'
    if dot:
        body += f'<circle cx="{n(x + 13)}" cy="{n(y + 12)}" r="4" fill="{colour}"/>'
    return body + type_.text(words, x + lead, y + 16.6, size, 500, colour), wide


HAND = '<path d="M4 2l11 8-5 1.2 3 5.4-2 1.1-3-5.4L4 16z" fill="#f7f5ee" stroke="#070604" stroke-width="1"/>'


def motion(ways):
    """The clock of the four scenes. `ways` are the three places of the dot that goes from the issue to the queue."""
    p = lambda seconds: n(seconds / LOOP * 100, 2) + "%"
    return (
        f"g,path,rect{{animation-duration:{LOOP}s;animation-iteration-count:infinite;animation-timing-function:linear}}.alt{{opacity:0}}"
        f"@keyframes scene{{0%{{opacity:0}}{p(.35)}{{opacity:1}}{p(PART - .35)}{{opacity:1}}{p(PART)},to{{opacity:0}}}}.scene{{animation-name:scene}}"
        f"@keyframes in{{0%{{opacity:0;transform:translateY(7px)}}{p(.45)},{p(9)}{{opacity:1;transform:none}}{p(9.1)},to{{opacity:0;transform:translateY(7px)}}}}.in{{animation-name:in;animation-timing-function:cubic-bezier(.2,.7,.2,1)}}"
        f"@keyframes out{{0%{{opacity:1}}{p(.3)},{p(9)}{{opacity:0}}{p(9.1)},to{{opacity:1}}}}.out{{animation-name:out}}"
        f"@keyframes type{{0%{{opacity:0;transform:translateX(-10px)}}{p(.25)},{p(9)}{{opacity:1;transform:none}}{p(9.1)},to{{opacity:0}}}}.type{{animation-name:type}}"
        f"@keyframes pop{{0%{{opacity:0;transform:scale(.5)}}{p(.2)}{{opacity:1;transform:scale(1.14)}}{p(.4)},{p(9)}{{opacity:1;transform:none}}{p(9.1)},to{{opacity:0}}}}.pop,.slot{{animation-name:pop}}"
        f"@keyframes hand{{0%{{opacity:0;transform:translate(110px,54px)}}{p(.25)}{{opacity:1}}{p(.75)}{{transform:none}}{p(.9)}{{transform:scale(.8)}}{p(1.05)}{{opacity:1;transform:none}}{p(1.6)},to{{opacity:0;transform:none}}}}.hand{{animation-name:hand;opacity:0}}"
        f"@keyframes press{{0%{{transform:none;opacity:1}}{p(.12)}{{transform:scale(.95)}}{p(.4)}{{transform:none;opacity:1}}{p(.8)},{p(9)}{{opacity:.28}}{p(9.1)},to{{opacity:1}}}}.press{{animation-name:press}}"
        f"@keyframes grow{{0%{{transform:scaleX(0)}}{p(.9)},{p(9)}{{transform:none}}{p(9.1)},to{{transform:scaleX(0)}}}}.grow{{animation-name:grow}}"
        f"@keyframes tick{{0%{{stroke-dashoffset:1}}{p(.35)},{p(9)}{{stroke-dashoffset:0}}{p(9.1)},to{{stroke-dashoffset:1}}}}.tick{{animation-name:tick}}"
        f"@keyframes ride{{0%{{stroke-dashoffset:100}}{p(2.9)},{p(9)}{{stroke-dashoffset:0}}{p(9.1)},to{{stroke-dashoffset:100}}}}.ride{{animation-name:ride}}"
        f"@keyframes draw{{0%{{stroke-dashoffset:100}}{p(1.7)},{p(9)}{{stroke-dashoffset:0}}{p(9.1)},to{{stroke-dashoffset:100}}}}.draw{{animation-name:draw}}"
        f"@keyframes join{{0%{{stroke-dashoffset:100}}{p(.6)},{p(9)}{{stroke-dashoffset:0}}{p(9.1)},to{{stroke-dashoffset:100}}}}.join{{animation-name:join;stroke-dashoffset:100}}"
        f"@keyframes token{{0%{{opacity:0;transform:translateX({ways[0]}px)}}{p(.15)}{{opacity:1}}{p(.9)}{{opacity:1;transform:translateX({ways[1]}px)}}{p(1.55)}{{opacity:1;transform:translateX({ways[1]}px)}}{p(2.4)}{{opacity:1;transform:translateX({ways[2]}px)}}{p(2.5)},to{{opacity:0;transform:translateX({ways[2]}px)}}}}.token{{animation-name:token;opacity:0}}"
        f"@keyframes on{{0%{{opacity:0}}{p(.4)},{p(PART - .3)}{{opacity:1}}{p(PART + .1)},to{{opacity:0}}}}.on{{animation-name:on;opacity:0}}"
        + "".join(f"@keyframes stop{i}{{{f'0%,{p(i * PART)}{{opacity:0}}' if i else ''}{p(i * PART + .4)},{p(LOOP - .5)}{{opacity:1}}to{{opacity:0}}}}.stop{i}{{animation-name:stop{i}}}" for i in range(4)) +
        f"@keyframes rail{{0%{{stroke-dashoffset:100}}{p(PART)}{{stroke-dashoffset:67}}{p(2 * PART)}{{stroke-dashoffset:34}}{p(3 * PART + .4)}{{stroke-dashoffset:9}}{p(3 * PART + 5)}{{stroke-dashoffset:0;opacity:1}}{p(LOOP - .4)}{{stroke-dashoffset:0;opacity:1}}to{{stroke-dashoffset:0;opacity:0}}}}.rail{{animation-name:rail}}"
        "@keyframes spin{to{transform:rotate(1turn)}}.beam{animation:spin 2s linear infinite}@keyframes dots{to{stroke-dashoffset:-16}}.dots{animation:dots 1.4s linear infinite}"
    )


def how():
    t, high = Type(), 496
    scene = [0]

    def when(seconds):
        return f"animation-delay:{n(scene[0] * PART + seconds - LOOP, 2)}s"

    def show(body, seconds, kind="in"):
        return f'<g class="{kind}" style="{when(seconds)}">{body}</g>'

    # The branch above the window. Its bright copy is drawn as the scenes go by.
    twig = "M92 74C132 74 132 32 172 32H664C704 32 704 74 744 74"
    stops = [(92, 74, BLUE, "Issue"), (300, 32, WRITER, "Change"), (536, 32, REVIEWER, "Checks and review"), (744, 74, RED, "Merged")]
    rail = f'<path d="M10 74H828" stroke="url(#ends)" stroke-width="2"/><path d="{twig}" fill="none" stroke="$LINE" stroke-width="2"/>'
    rail += f'<path class="rail" d="{twig}" pathLength="100" stroke-dasharray="100" fill="none" stroke="url(#twig)" stroke-width="2.4" stroke-linecap="round"/>'
    rail += t.mono("main", 14, 96, 12.5, FAINT)
    for i, (x, y, colour, words) in enumerate(stops):
        scene[0] = i
        rail += f'<circle cx="{x}" cy="{y}" r="6" fill="$GROUND" stroke="#4a473f" stroke-width="2"/>'
        rail += f'<g class="stop{i}"><circle cx="{x}" cy="{y}" r="12" fill="{colour}" fill-opacity=".2"/><circle cx="{x}" cy="{y}" r="6" fill="{colour}"/></g>'
        low = y + 28 if y > 50 else y + 28
        rail += t.text(words, x, low, 14, 500, DUST, anchor="middle") + f'<g class="on" style="{when(0)}">{t.text(words, x, low, 14, 500, PAPER, anchor="middle")}</g>'

    top, scenes = 118, []
    left, right = 30, 808

    # 1. The issue gets its label, CADE finds it and puts it in the queue.
    scene[0] = 0
    s = icon("issue", left, top + 24, 20, GREEN) + t.text("Add CSV export", left + 32, top + 41, 20, 600) + t.text("issue #412", right, top + 40, 14, 400, DUST, anchor="end")
    s += show(t.text("The list can be saved as JSON only. Add CSV with a header row.", left, top + 76, 15, 400, DUST), 0.2)
    first, wide = chip(t, "enhancement", left + 84, top + 98, DUST, dot=False)
    label, wide2 = chip(t, "agent", left + 84 + wide + 10, top + 98, BLUE, dot=False)
    lx = left + 84 + wide + 10
    s += show(icon("tag", left, top + 102, 16) + t.text("Labels", left + 24, top + 114.6, 14, 400, DUST) + first, 0.3)
    s += f'<g class="pop" style="{when(1.25)};transform-origin:{n(lx + wide2 / 2)}px {top + 110}px">{label}</g>'
    s += f'<g transform="translate({n(lx + 26)} {top + 108})"><g class="hand" style="{when(0.35)}">{HAND}</g></g>'
    px, py = [150, 419, 688], top + 228
    pipe = "".join(f'<path class="dots" d="M{px[i] + 48} {py}H{px[i + 1] - 48}" stroke="{FAINT}" stroke-width="1.6" stroke-dasharray="1 7" stroke-linecap="round"/>' for i in (0, 1))
    pipe += f'<rect x="{px[0] - 31}" y="{py - 31}" width="62" height="62" rx="14" fill="$CARD" stroke="$LINE"/>' + brand("github", px[0] - 17, py - 17, 34)
    pipe += f'<circle cx="{px[1]}" cy="{py}" r="35" fill="$CARD" stroke="$LINE"/><circle cx="{px[1]}" cy="{py}" r="22" fill="none" stroke="$LINE"/><circle cx="{px[1]}" cy="{py}" r="9" fill="none" stroke="$LINE"/>'
    pipe += f'<g transform="translate({px[1]} {py})"><g class="beam"><path d="M0 0L-24-25A35 35 0 0 1 0-35Z" fill="{BLUE}" fill-opacity=".28"/><path d="M0 0V-35" stroke="{BLUE}" stroke-width="1.6"/></g></g>'
    pipe += "".join(f'<rect x="{px[2] - 53 + i * 37}" y="{py - 16}" width="32" height="32" rx="7" fill="$CARD" stroke="$LINE"/>' for i in range(3))
    for x, one, two in zip(px, ("Your repository", "CADE reads it", "Queue"), ("on GitHub", "every minute", "an agent picks it up")):
        pipe += t.text(one, x, py + 62, 15, 600, anchor="middle") + t.text(two, x, py + 82, 13.5, 400, DUST, anchor="middle")
    pipe += f'<g class="slot" style="{when(4.3)};transform-origin:{px[2] - 37}px {py}px"><rect x="{px[2] - 53}" y="{py - 16}" width="32" height="32" rx="7" fill="{BLUE}" fill-opacity=".22" stroke="{BLUE}"/>{t.mono("412", px[2] - 37, py + 4.4, 12, PAPER, "middle")}</g>'
    pipe += f'<g transform="translate(0 {py})"><g class="token" style="{when(1.9)}"><circle r="11" fill="{BLUE}" fill-opacity=".25"/><circle r="5" fill="{BLUE}"/></g></g>'
    s += show(pipe, 0.45)
    scenes.append(s)

    # 2. An agent writes the change in its sandbox.
    scene[0] = 1
    role, wide = chip(t, "Writer", left, top + 20, WRITER)
    s = role + brand("docker", left + wide + 16, top + 22, 20, "#2496ed") + t.text("Docker sandbox, 4 GiB, 2 CPUs", left + wide + 44, top + 37, 14, 400, DUST) + t.mono("turn 7 of 30", right, top + 37, 13, anchor="end")
    s += show(t.text("The service already picks a format by name, so CSV can be one more class.", left, top + 74, 15), 0.2)
    ty = top + 96
    ide = f'<rect x="{left}" y="{ty}" width="{right - left}" height="204" rx="10" fill="$PANEL" stroke="$LINE"/><path d="M{left + 246} {ty}v204M{left + 246} {ty + 32}H{right}" stroke="$LINE"/>'
    ide += icon("folder", left + 14, ty + 13, 16) + t.mono("src/Export", left + 38, ty + 25, 12.5)
    ide += icon("folder", left + 14, ty + 125, 16) + t.mono("tests/Export", left + 38, ty + 137, 12.5)
    files = [("ExportService.cs", "read", 53, 0.6), ("JsonFormat.cs", "read", 81, 1.0), ("CsvFormat.cs", "new", 109, 1.5), ("CsvFormatTests.cs", "new", 165, 3.7)]
    for name, state, dy, at in files:
        row = brand("csharp", left + 30, ty + dy - 12, 15) + t.mono(name, left + 52, ty + dy, 12.5, PAPER) + t.mono(state, left + 236, ty + dy, 12.5, WRITER if state == "new" else FAINT, "end")
        ide += show(row, at)
    ide += brand("csharp", left + 260, ty + 9, 15) + t.mono("src/Export/CsvFormat.cs", left + 282, ty + 21, 12.5, PAPER) + t.mono("11 new lines", right - 14, ty + 21, 12.5, FAINT, "end")
    key, kind, string = WRITER, "#b594ff", "#ff9fb0"
    code = [
        [("public sealed class ", key), ("CsvFormat", kind), (" : ", DUST), ("IExportFormat", kind)],
        [("{", DUST)],
        [("  public string ", key), ("Name => ", PAPER), ('"csv"', string), (";", DUST)],
        [("  public string ", key), ("Write(", PAPER), ("IReadOnlyList<Row>", kind), (" rows)", PAPER)],
        [("  {", DUST)],
        [("    var ", key), ("text = ", PAPER), ("new ", key), ("StringBuilder", kind), ("(Header(rows));", PAPER)],
        [("    foreach ", key), ("(", PAPER), ("var ", key), ("row ", PAPER), ("in ", key), ("rows) text.AppendLine(Line(row));", PAPER)],
        [("    return ", key), ("text.ToString();", PAPER)],
        [("  }", DUST)],
    ]
    for i, line in enumerate(code):
        ide += show(t.runs(line, left + 262, ty + 52 + i * 17.6, 12.5, 400, MONO), 1.6 + i * 0.22, "type")
    s += show(ide, 0.35)
    test = icon("term", left, top + 322, 18) + t.mono("dotnet test --filter Export", left + 28, top + 335.4, 13, PAPER)
    test += f'<rect x="{left + 262}" y="{top + 328}" width="400" height="6" rx="3" fill="$LINE"/><rect class="grow" style="{when(4.2)};transform-origin:{left + 262}px 0" x="{left + 262}" y="{top + 328}" width="400" height="6" rx="3" fill="{GREEN}"/>'
    test += show(t.mono("12 passed", right, top + 335.4, 13, GREEN, "end", 500), 5.1)
    s += show(test, 0.55)
    scenes.append(s)

    # 3. The checks of the project, then a second agent.
    scene[0] = 2
    role, wide = chip(t, "Checks", left, top + 20, CHECKS)
    s = role + icon("shield", left + wide + 16, top + 23, 18) + t.text("rules of your project", left + wide + 42, top + 37, 14, 400, DUST) + t.mono("commit a41c9e2", right, top + 37, 13, anchor="end") + icon("commit", right - 136, top + 24, 18)
    gates = [("flask", "Tests and build", "the checks of your project", "214 tests pass"), ("lock", "Integrity", "no test was switched off", "0 switched off"), ("ruler", "Size limit", "the change stays small", "86 lines changed")]
    gw, gy = 246, top + 86
    s += f'<path d="M{left} {gy - 18}H{right}" stroke="$LINE" stroke-width="2"/><path class="ride" style="{when(0.5)}" d="M{left} {gy - 18}H{right}" pathLength="100" stroke-dasharray="100" stroke="{REVIEWER}" stroke-width="2.4" stroke-linecap="round"/>'
    for i, (sign, name, words, result) in enumerate(gates):
        gx, at = left + i * (gw + 20), 1.0 + i * 0.85
        s += f'<circle cx="{gx + gw / 2}" cy="{gy - 18}" r="5" fill="{INK}" stroke="#4a473f" stroke-width="2"/><g class="in" style="{when(at)}"><circle cx="{gx + gw / 2}" cy="{gy - 18}" r="5.5" fill="{REVIEWER}"/></g>'
        s += f'<rect x="{gx}" y="{gy}" width="{gw}" height="126" rx="12" fill="$CARD" stroke="$LINE"/><rect class="in" style="{when(at)}" x="{gx}" y="{gy}" width="{gw}" height="126" rx="12" fill="{REVIEWER}" fill-opacity=".05" stroke="{REVIEWER}" stroke-opacity=".6"/>'
        s += icon(sign, gx + 18, gy + 17, 20, PAPER) + t.text(name, gx + 18, gy + 62, 16, 600) + t.text(words, gx + 18, gy + 83, 13.5, 400, DUST)
        s += show(t.mono(result, gx + 18, gy + 109, 12.5, GREEN), at + 0.2)
        s += f'<path class="tick" style="{when(at + 0.15)}" pathLength="1" stroke-dasharray="1" d="M{gx + gw - 36} {gy + 28}l5.5 5.5 11-12.5" fill="none" stroke="{GREEN}" stroke-width="2.4" stroke-linecap="round" stroke-linejoin="round"/>'
    ry = gy + 146
    role, wide = chip(t, "Reviewer", left + 76, ry + 14, REVIEWER)
    panel = f'<rect x="{left}" y="{ry}" width="{right - left}" height="84" rx="12" fill="$CARD" stroke="{REVIEWER}" stroke-opacity=".5"/><circle cx="{left + 40}" cy="{ry + 42}" r="21" fill="{REVIEWER}" fill-opacity=".14" stroke="{REVIEWER}" stroke-opacity=".6"/>' + icon("eye", left + 29, ry + 31, 22, REVIEWER)
    panel += role + icon("loop", right - 236, ry + 33, 17) + t.text("A no starts a fix run,", right - 210, ry + 37, 14, 400, DUST) + t.text("twice at most", right - 210, ry + 56, 14, 400, DUST)
    panel += show(t.text("Approved. It can go to the owner.", left + 76, ry + 62, 16, 500), 4.3)
    s += show(panel, 3.5)
    scenes.append(s)

    # 4. The branch comes back to main.
    scene[0] = 3
    s = icon("pr", left, top + 23, 20, GREEN) + t.text("Add CSV export", left + 32, top + 41, 20, 600) + t.text("pull request #78", right, top + 40, 14, 400, DUST, anchor="end")
    gy = top + 78
    graph = f'<path d="M{left} {gy + 92}H{right}" stroke="#3a3832" stroke-width="2"/><path class="draw" style="{when(0.4)}" pathLength="100" stroke-dasharray="100" d="M{left + 50} {gy + 92}C{left + 98} {gy + 92} {left + 98} {gy + 18} {left + 146} {gy + 18}H{left + 560}" fill="none" stroke="url(#twig)" stroke-width="2.4"/>'
    graph += f'<path class="join" style="{when(4.6)}" pathLength="100" stroke-dasharray="100" d="M{left + 560} {gy + 18}C{left + 608} {gy + 18} {left + 608} {gy + 92} {left + 656} {gy + 92}" fill="none" stroke="{RED}" stroke-width="2.4"/><circle cx="{left + 50}" cy="{gy + 92}" r="6" fill="{FAINT}"/>'
    graph += t.mono("agent/project-issue-412", left + 146, gy + 2, 12.5) + t.mono("main", left, gy + 116, 12.5)
    for dx, colour, words, at in ((220, WRITER, "change", 1.0), (355, CHECKS, "checks pass", 1.4), (490, REVIEWER, "approved", 1.8)):
        graph += show(f'<circle cx="{left + dx}" cy="{gy + 18}" r="7" fill="{colour}"/>' + t.text(words, left + dx, gy + 45, 13.5, 400, DUST, anchor="middle"), at)
    graph += show(f'<circle cx="{left + 656}" cy="{gy + 92}" r="8" fill="{RED}"/>' + t.text("merged", left + 656, gy + 118, 13.5, 500, PAPER, anchor="middle"), 5.1)
    s += graph
    sy = top + 240
    label, wide = chip(t, "agent:routine", 0, sy, BLUE, dot=False)
    label, _ = chip(t, "agent:routine", right - wide, sy, BLUE, dot=False)
    stats = t.mono("+86", left, sy + 17, 14, GREEN, weight=500) + t.mono("−4", left + 38, sy + 17, 14, "#f85149", weight=500) + "".join(f'<rect x="{left + 68 + i * 13}" y="{sy + 7}" width="10" height="10" rx="2" fill="{GREEN if i < 4 else "#f85149"}"/>' for i in range(5))
    stats += t.text("3 files changed", left + 146, sy + 17, 14, 400, DUST) + label
    s += show(stats, 0.9)
    by = sy + 48
    s += f'<path d="M{left} {by - 8}H{right}" stroke="$LINE"/>'
    s += f'<g class="out" style="{when(4.6)}"><circle cx="{left + 6}" cy="{by + 25}" r="5" fill="{AMBER}"/>{t.text("Ready", left + 22, by + 30.4, 15, 600)}{t.text("checks passed, review approved", left + 72, by + 30.4, 14, 400, DUST)}</g>'
    s += f'<g class="in alt" style="{when(4.8)}"><circle cx="{left + 6}" cy="{by + 25}" r="5" fill="{GREEN}"/>{t.text("Merged", left + 22, by + 30.4, 15, 600)}{t.text("the branch is in main", left + 82, by + 30.4, 14, 400, DUST)}</g>'
    bw = 178
    s += f'<g class="press" style="{when(4.2)};transform-origin:{right - bw / 2}px {by + 25}px"><rect x="{right - bw}" y="{by + 5}" width="{bw}" height="40" fill="{PAPER}"/>{t.text("Merge pull request", right - bw / 2, by + 30.4, 15, 500, INK, anchor="middle")}</g>'
    s += f'<g transform="translate({right - 60} {by + 24})"><g class="hand" style="{when(3.35)}">{HAND}</g></g>'
    scenes.append(s)

    body = rail + f'<rect x=".5" y="{top + .5}" width="{W - 1}" height="{high - top - 1}" rx="14" fill="$PANEL" stroke="$LINE"/>'
    for i, s in enumerate(scenes):
        body += f'<g class="scene" style="animation-delay:{n(i * PART - LOOP)}s"{"" if i == 0 else " opacity=\"0\""}>{s}</g>'
    css = motion((px[0] + 34, px[1] - 14, px[2] - 60))
    defs = (
        f'<linearGradient id="ends" gradientUnits="userSpaceOnUse" x1="0" x2="{W}" y1="0" y2="0"><stop stop-color="#3a3832" stop-opacity="0"/><stop offset=".08" stop-color="#4a473f"/><stop offset=".92" stop-color="#4a473f"/><stop offset="1" stop-color="#3a3832" stop-opacity="0"/></linearGradient>'
        f'<linearGradient id="twig" gradientUnits="userSpaceOnUse" x1="92" x2="744" y1="0" y2="0"><stop stop-color="{WRITER}"/><stop offset=".65" stop-color="{REVIEWER}"/><stop offset="1" stop-color="{RED}"/></linearGradient>'
    )
    write("how-it-works", high, "An issue gets a label, an agent writes the change, checks and a reviewer read it, and the pull request is merged", body, css, defs, t)


def agents():
    t, high = Type(), 420
    spots = {
        "issue": (58, 178, PAPER, "Issue", "label agent", None),
        "planner": (214, 84, PLANNER, "Planner", "splits an epic", "tree"),
        "writer": (370, 178, WRITER, "Writer", "changes the code", "pen"),
        "checks": (512, 178, CHECKS, "Checks", "your own rules", "flask"),
        "reviewer": (654, 178, REVIEWER, "Reviewer", "reads the diff", "eye"),
        "pull": (780, 178, GREEN, "Pull request", "ready to merge", "pr"),
        "sweep": (512, 336, SWEEP, "Night sweep", "looks for problems", "moon"),
        "triage": (288, 336, TRIAGE, "Triage", "sorts the findings", "funnel"),
    }
    wires = [
        ("M92 178H336", BLUE, 0, "issue"), ("M84 156C110 104 140 84 180 84", BLUE, 1.2, "issue"),
        ("M248 84C300 84 318 116 346 152", PLANNER, 2.0, "planner"), ("M248 78C312 72 340 104 356 146", PLANNER, 2.5, "planner"), ("M246 92C290 96 312 128 340 162", PLANNER, 3.0, "planner"),
        ("M404 178H478", WRITER, 0.9, "writer"), ("M546 178H620", CHECKS, 1.8, "checks"), ("M688 178H746", REVIEWER, 2.7, "reviewer"),
        ("M640 146C600 62 440 62 390 146", RED, 4.2, "fix"), ("M500 146C484 112 424 112 402 152", RED, 5.4, "fix"),
        ("M780 266C778 312 690 336 548 336", GREEN, 3.9, "main"), ("M478 336H322", SWEEP, 5.2, "sweep"), ("M254 336C130 336 62 320 58 266", TRIAGE, 6.4, "triage"),
    ]
    body = ""
    for path, colour, at, kind in wires:
        dash = ' stroke-dasharray="2 6"' if kind == "fix" else ""
        body += f'<path d="{path}" fill="none" stroke="{colour}" stroke-opacity=".32" stroke-width="1.6" stroke-linecap="round"{dash}/>'
        body += f'<g fill="none" stroke-linecap="round" class="shot" style="animation-delay:{n(at - 8)}s"><path d="{path}" pathLength="100" stroke="{colour}" stroke-width="7" stroke-opacity=".25" stroke-dasharray="9 200"/><path d="{path}" pathLength="100" stroke="{colour}" stroke-width="2.6" stroke-dasharray="9 200"/></g>'
    body += t.text("fix run, twice at most", 514, 62, 13.5, 400, DUST, anchor="middle") + t.text("merged into main", 700, 296, 13.5, 400, DUST, anchor="end")
    for i, (key, (x, y, colour, name, job, sign)) in enumerate(spots.items()):
        body += f'<g class="node" style="animation-delay:{n(i * -0.9)}s;transform-origin:{x}px {y}px"><circle cx="{x}" cy="{y}" r="42" fill="{colour}" fill-opacity=".09"/></g><circle cx="{x}" cy="{y}" r="31" fill="$PANEL" stroke="{colour}" stroke-width="1.8"/>'
        body += brand("github", x - 15, y - 15, 30) if key == "issue" else icon(sign, x - 13, y - 13, 26, colour)
        body += t.text(name, x, y + 56, 15, 600, anchor="middle") + t.text(job, x, y + 75, 13, 400, DUST, anchor="middle")
    css = "@keyframes shot{0%{stroke-dashoffset:9;opacity:1}20%{stroke-dashoffset:-100;opacity:1}20.1%,to{stroke-dashoffset:-100;opacity:0}}.shot path{animation:shot 8s cubic-bezier(.4,.1,.5,1) infinite;animation-delay:inherit}@keyframes node{50%{transform:scale(1.12)}}.node{animation:node 7s ease-in-out infinite}"
    write("agents", high, "Five agent roles hand work to each other, from an issue to a pull request, and the night shift brings new issues", body, css, "", t)


def night(phone=False):
    sky, t, k = json.loads((HERE / "sky.json").read_text()), Type(), 0.838
    wide, high, loop = (360, 590, 18.0) if phone else (W, 500, 18.0)
    X, Y = (lambda x: (x - 497) * 0.42 + 180, lambda y: (y - 320) * 0.62 + 164) if phone else (lambda x: x * k, lambda y: y * k - 6)
    at = lambda ms: f"animation-delay:{n(ms / 1000 - loop, 2)}s"
    p = lambda ms: n(ms / 1000 / loop * 100, 2) + "%"
    begin, points, own = 900, sky["stars"], []

    def life(start, fade=300, stop=None):
        """A part that is dark before `start` and stays until the whole night fades, or until `stop`."""
        own.append(f"@keyframes l{len(own)}{{0%,{p(start)}{{opacity:0}}{p(start + fade)}{f',{p(stop)}' if stop else ',to'}{{opacity:1}}{f'{p(stop + 300)},to{{opacity:0}}' if stop else ''}}}")
        return f"animation-name:l{len(own) - 1}"

    def reading(start):
        own.append(f"@keyframes l{len(own)}{{0%,{p(start)}{{stroke-dashoffset:1}}{p(start + 420)},to{{stroke-dashoffset:0}}}}")
        return f"animation-name:l{len(own) - 1}"

    dice = seeded(5)
    body = stars(dice, 60 if phone else 170, wide, 320 if phone else high, lambda x, y: 1 - smooth(0.42, 0.98, math.hypot((x - wide / 2) / (wide / 2), (y - (160 if phone else high / 2)) / (160 if phone else high / 2))))
    body += f'<ellipse class="dawn" cx="{wide / 2}" cy="{high - 60}" rx="{wide * .4}" ry="60" fill="url(#dawn)"/>'
    lines, read, heads = "", "", ""
    for edge in sky["edges"]:
        a, b = points[edge["from"]], points[edge["to"]]
        path = f'M{n(X(a["x"]))} {n(Y(a["y"]))}L{n(X(b["x"]))} {n(Y(b["y"]))}'
        lines += path
        read += f'<path class="read" pathLength="1" stroke-dasharray="1" d="{path}" style="{reading(begin + edge["start"])}"/>'
        heads += f'<path class="head" pathLength="1" stroke-dasharray=".22 3" d="{path}" style="{at(begin + edge["start"])}"/>'
    body += f'<path d="{lines}" stroke="#baccff" stroke-opacity=".22" fill="none"/><g class="all" stroke="{SWEEP}" stroke-opacity=".4" fill="none">{read}</g><g stroke="{SWEEP}" stroke-width="2.2" stroke-linecap="round" fill="none">{heads}</g>'
    for star in points:
        x, y, size = X(star["x"]), Y(star["y"]), star["size"]
        body += f'<g transform="translate({n(x)} {n(y)})"><circle class="flash" r="{n(size * 4 + 4)}" fill="{SWEEP}" style="{at(begin + star["at"])}"/><circle r="{n(size * 1.9)}" fill="#baccff" fill-opacity=".22"/><circle r="{n(size * .82, 2)}" fill="#f2f5ff"/></g>'
    for group in [] if phone else sky["groups"]:
        body += t.mono(group["name"], X(group["cx"]), Y(group["cy"] - group["reach"] * 0.8 - 26), 13, "#8b887c", "middle")
    finds, judge = sky["finds"], begin + sky["span"] + 700
    hop, way, frames = 1250, [(-40, 330)], ""
    body += '<g class="all">'
    for i, find in enumerate(finds):
        star = points[find["star"]]
        x, y = X(star["x"]), Y(star["y"])
        way.append((x, y))
        said, kept = judge + i * hop + 900, find["verdict"] == "file"
        lx, ly = x + find["dx"] * k * 1.05, y + find["dy"] * k + 4
        # The name of the last finding would touch the edge of the picture.
        anchor = "middle" if find["align"] == "center" else "start"
        lx = min(lx, W - 112) if anchor == "middle" else lx
        lx = max(lx, 84) if anchor == "middle" else lx
        if i == 0:
            lx, ly = x - 30, ly + 6
        if phone:
            # A phone has no room for words in the sky, so the findings stand in a list under it.
            lx, ly, anchor = 44, 350 + i * 42, "start"
            body += f'<g class="find" style="{life(begin + star["at"])}"><circle cx="25" cy="{ly + 4}" r="6" fill="none" stroke="{GREEN if kept else DUST}" stroke-width="2"/></g>'
        up = not phone and find["dy"] < 0
        y1, y2 = (ly - 19, ly) if up else (ly, ly + 19)
        body += f'<circle class="ring" cx="{n(x)}" cy="{n(y)}" r="11" fill="none" stroke="{SWEEP}" stroke-width="1.6" style="{life(begin + star["at"], 300, said)}"/>'
        body += f'<g class="find" style="{life(begin + star["at"])}">{t.text(find["name"], lx, y1, 14.5, 500, anchor=anchor)}</g>'
        if kept:
            body += f'<g class="said" style="{life(said)}"><circle cx="{n(x)}" cy="{n(y)}" r="19" fill="{GREEN}" fill-opacity=".2"/><circle cx="{n(x)}" cy="{n(y)}" r="8.5" fill="{INK}" stroke="{GREEN}" stroke-width="2.2"/><circle cx="{n(x)}" cy="{n(y)}" r="2.8" fill="{GREEN}"/></g>'
        else:
            body += f'<circle class="said" cx="{n(x)}" cy="{n(y)}" r="9" fill="none" stroke="{DUST}" stroke-opacity=".6" style="{life(said)}"/>'
        body += f'<g class="said" style="{life(said)}">{t.text(find["words"], lx, y2, 13.5, 400, GREEN if kept else DUST, anchor=anchor)}</g>'
    body += "</g>"
    way.append((wide + 50, 130))
    for i, (x, y) in enumerate(way):
        arrive = judge + (i - 1) * hop
        frames += f"{p(arrive + 200)}{{transform:translate({n(x)}px,{n(y)}px)}}" + (f"{p(arrive + 750)}{{transform:translate({n(x)}px,{n(y)}px)}}" if 0 < i < len(way) - 1 else "")
    body += f'<g class="walk"><circle r="17" fill="{TRIAGE}" fill-opacity=".22"/><circle r="5" fill="{TRIAGE}"/><circle r="2" fill="{PAPER}"/></g>'
    end = judge + len(finds) * hop
    said = [(0, begin, "The night window opens", DUST), (begin, judge - 300, "A sweep run reads the repository", SWEEP), (judge - 300, end, "A triage run judges every finding", TRIAGE), (end, loop * 1000 - 300, "By morning three real problems are issues", GREEN)]
    captions = ""
    for i, (start, stop, words, colour) in enumerate(said):
        captions += f"@keyframes c{i}{{0%,{p(start)}{{opacity:0}}{p(start + 300)},{p(stop - 200)}{{opacity:1}}{p(stop + 100)},to{{opacity:0}}}}.c{i}{{animation:c{i} {loop}s linear infinite}}"
        body += f'<g class="c{i}"{"" if i == 3 else " opacity=\"0\""}><circle cx="{25 if phone else 32}" cy="{high - 25 if phone else high - 31}" r="4.5" fill="{colour}"/>{t.text(words, 44 if phone else 46, high - 20 if phone else high - 26, 14.5 if phone else 15, 500)}</g>'
    css = (
        STAR_CSS + captions + "".join(own)
        + f".read,.head,.flash,.ring,.find,.said{{animation-duration:{loop}s;animation-iteration-count:infinite;animation-timing-function:linear}}"
        f"@keyframes all{{0%,{p(loop * 1000 - 900)}{{opacity:1}}{p(loop * 1000 - 60)},to{{opacity:0}}}}.all{{animation:all {loop}s linear infinite}}"
        f"@keyframes head{{0%{{stroke-dashoffset:.22;opacity:1}}{p(480)}{{stroke-dashoffset:-1;opacity:1}}{p(481)},to{{stroke-dashoffset:-1;opacity:0}}}}.head{{animation-name:head;opacity:0}}"
        f"@keyframes flash{{0%{{opacity:.55}}{p(900)},to{{opacity:0}}}}.flash{{animation-name:flash;opacity:0}}"
        f"@keyframes walk{{0%,{frames}to{{transform:translate({wide + 50}px,130px)}}}}"
        + f".walk{{transform:translate(-60px,0);animation:walk {loop}s cubic-bezier(.45,0,.4,1) infinite}}"
        + f"@keyframes dawn{{0%,{p(end - 400)}{{opacity:0}}{p(end + 1200)},{p(loop * 1000 - 800)}{{opacity:1}}to{{opacity:0}}}}.dawn{{animation:dawn {loop}s linear infinite}}"
    )
    defs = '<radialGradient id="dawn"><stop stop-color="#ff9f5a" stop-opacity=".2"/><stop offset=".5" stop-color="#de8caa" stop-opacity=".08"/><stop offset="1" stop-color="#a67dff" stop-opacity="0"/></radialGradient>'
    write("night-phone" if phone else "night", high, "A night run reads the repository as a constellation of files and turns three findings into issues", body, css, defs, t, wide=wide)


if __name__ == "__main__":
    how()
    agents()
    night()
    night(phone=True)
