"""Phone versions of the two widest pictures. A README column on a phone is about 330 px wide, so they get a layout of their own."""
from scenes import *  # noqa: F403

WIDE = 360


def how_phone():
    t, high, top = Type(), 480, 104
    left, right = 18, 342
    scene = [0]

    def when(seconds):
        return f"animation-delay:{n(scene[0] * PART + seconds - LOOP, 2)}s"

    def show(body, seconds, kind="in"):
        return f'<g class="{kind}" style="{when(seconds)}">{body}</g>'

    twig = "M32 66C58 66 58 28 84 28H276C302 28 302 66 328 66"
    rail = f'<path d="M4 66H356" stroke="url(#ends)" stroke-width="2"/><path d="{twig}" fill="none" stroke="$LINE" stroke-width="2"/>'
    rail += f'<path class="rail" d="{twig}" pathLength="100" stroke-dasharray="100" fill="none" stroke="url(#twig)" stroke-width="2.4" stroke-linecap="round"/>'
    for i, (x, y, colour, words) in enumerate(((32, 66, BLUE, "Issue"), (128, 28, WRITER, "Change"), (228, 28, REVIEWER, "Review"), (328, 66, RED, "Merged"))):
        scene[0] = i
        rail += f'<circle cx="{x}" cy="{y}" r="5.5" fill="$GROUND" stroke="#4a473f" stroke-width="2"/>'
        rail += f'<g class="stop{i}"><circle cx="{x}" cy="{y}" r="11" fill="{colour}" fill-opacity=".2"/><circle cx="{x}" cy="{y}" r="5.5" fill="{colour}"/></g>'
        rail += t.text(words, x, y + 27, 13.5, 500, DUST, anchor="middle") + f'<g class="on" style="{when(0)}">{t.text(words, x, y + 27, 13.5, 500, PAPER, anchor="middle")}</g>'
    scenes = []

    # 1. The issue.
    scene[0] = 0
    s = icon("issue", left, top + 18, 18, GREEN) + t.text("Add CSV export", left + 27, top + 33, 18, 600) + t.text("issue #412", right, top + 32, 13.5, 400, DUST, anchor="end")
    s += show(t.text("The list can be saved as JSON only.", left, top + 64, 15, 400, DUST) + t.text("Add CSV with a header row.", left, top + 86, 15, 400, DUST), 0.2)
    first, wide = chip(t, "enhancement", left, top + 104, DUST, dot=False)
    lx = left + wide + 10
    label, wide2 = chip(t, "agent", lx, top + 104, BLUE, dot=False)
    s += show(first, 0.3) + f'<g class="pop" style="{when(1.25)};transform-origin:{n(lx + wide2 / 2)}px {top + 116}px">{label}</g>'
    s += f'<g transform="translate({n(lx + 26)} {top + 114})"><g class="hand" style="{when(0.35)}">{HAND}</g></g>'
    px, py = [66, 180, 292], top + 222
    pipe = "".join(f'<path class="dots" d="M{px[i] + 38} {py}H{px[i + 1] - (40 if i == 0 else 52)}" stroke="{FAINT}" stroke-width="1.6" stroke-dasharray="1 7" stroke-linecap="round"/>' for i in (0, 1))
    pipe += f'<rect x="{px[0] - 28}" y="{py - 28}" width="56" height="56" rx="13" fill="$CARD" stroke="$LINE"/>' + brand("github", px[0] - 15, py - 15, 30)
    pipe += "".join(f'<circle cx="{px[1]}" cy="{py}" r="{r}" fill="{"$CARD" if r == 31 else "none"}" stroke="$LINE"/>' for r in (31, 20, 8))
    pipe += f'<g transform="translate({px[1]} {py})"><g class="beam"><path d="M0 0L-21-22A31 31 0 0 1 0-31Z" fill="{BLUE}" fill-opacity=".28"/><path d="M0 0V-31" stroke="{BLUE}" stroke-width="1.6"/></g></g>'
    pipe += "".join(f'<rect x="{px[2] - 44 + i * 31}" y="{py - 14}" width="28" height="28" rx="6" fill="$CARD" stroke="$LINE"/>' for i in range(3))
    for x, one, two in zip(px, ("Your repo", "CADE reads it", "Queue"), ("on GitHub", "every minute", "an agent takes it")):
        pipe += t.text(one, x, py + 56, 14.5, 600, anchor="middle") + t.text(two, x, py + 76, 13, 400, DUST, anchor="middle")
    pipe += f'<g class="slot" style="{when(4.3)};transform-origin:{px[2] - 30}px {py}px"><rect x="{px[2] - 44}" y="{py - 14}" width="28" height="28" rx="6" fill="{BLUE}" fill-opacity=".22" stroke="{BLUE}"/>{t.mono("412", px[2] - 30, py + 4.4, 12, PAPER, "middle")}</g>'
    pipe += f'<g transform="translate(0 {py})"><g class="token" style="{when(1.9)}"><circle r="10" fill="{BLUE}" fill-opacity=".25"/><circle r="4.6" fill="{BLUE}"/></g></g>'
    s += show(pipe, 0.45)
    scenes.append(s)

    # 2. The writer in its sandbox.
    scene[0] = 1
    role, wide = chip(t, "Writer", left, top + 16, WRITER)
    s = role + t.mono("turn 7 of 30", right, top + 33, 13, anchor="end")
    s += brand("docker", left, top + 52, 20, "#2496ed") + t.text("Docker sandbox, 4 GiB, 2 CPUs", left + 29, top + 67, 14, 400, DUST)
    ty = top + 84
    ide = f'<rect x="{left}" y="{ty}" width="{right - left}" height="238" rx="10" fill="$PANEL" stroke="$LINE"/><path d="M{left} {ty + 88}H{right}" stroke="$LINE"/>'
    for name, state, dy, at in (("JsonFormat.cs", "read", 25, 0.6), ("CsvFormat.cs", "new", 49, 1.2), ("CsvFormatTests.cs", "new", 73, 3.7)):
        ide += show(brand("csharp", left + 12, ty + dy - 12, 15) + t.mono(name, left + 34, ty + dy, 13, PAPER) + t.mono(state, right - 12, ty + dy, 13, WRITER if state == "new" else FAINT, "end"), at)
    key, kind, string = WRITER, REVIEWER, "#ff9fb0"
    code = [
        [("public sealed class ", key), ("CsvFormat", kind)],
        [("{", DUST)],
        [("  public string ", key), ("Name => ", PAPER), ('"csv"', string), (";", DUST)],
        [("  public string ", key), ("Write(rows)", PAPER)],
        [("  {", DUST)],
        [("    foreach ", key), ("(", PAPER), ("var ", key), ("row ", PAPER), ("in ", key), ("rows)", PAPER)],
        [("      text.AppendLine(Line(row));", PAPER)],
        [("  }", DUST)],
    ]
    for i, line in enumerate(code):
        ide += show(t.runs(line, left + 14, ty + 109 + i * 17.2, 13, 400, MONO), 1.4 + i * 0.25, "type")
    s += show(ide, 0.35)
    test = icon("term", left, top + 337, 18) + t.mono("dotnet test", left + 26, top + 350.4, 13, PAPER)
    test += f'<rect x="{left + 124}" y="{top + 343}" width="112" height="6" rx="3" fill="$LINE"/><rect class="grow" style="{when(4.2)};transform-origin:{left + 124}px 0" x="{left + 124}" y="{top + 343}" width="112" height="6" rx="3" fill="{GREEN}"/>'
    s += show(test + show(t.mono("12 passed", right, top + 350.4, 13, GREEN, "end", 500), 5.1), 0.55)
    scenes.append(s)

    # 3. Checks and the reviewer.
    scene[0] = 2
    role, wide = chip(t, "Checks", left, top + 16, CHECKS)
    s = role + t.mono("commit a41c9e2", right, top + 33, 13, anchor="end")
    for i, (sign, name, result) in enumerate((("flask", "Tests and build", "214 tests pass"), ("lock", "Integrity", "0 tests switched off"), ("ruler", "Size limit", "86 lines changed"))):
        y, at = top + 54 + i * 66, 0.9 + i * 0.85
        s += f'<rect x="{left}" y="{y}" width="{right - left}" height="58" rx="11" fill="$CARD" stroke="$LINE"/><rect class="in" style="{when(at)}" x="{left}" y="{y}" width="{right - left}" height="58" rx="11" fill="{REVIEWER}" fill-opacity=".05" stroke="{REVIEWER}" stroke-opacity=".6"/>'
        s += icon(sign, left + 16, y + 19, 20, PAPER) + t.text(name, left + 52, y + 24.5, 15.5, 600) + show(t.mono(result, left + 52, y + 44.5, 13, GREEN), at + 0.2)
        s += f'<path class="tick" style="{when(at + 0.15)}" pathLength="1" stroke-dasharray="1" d="M{right - 38} {y + 29}l5.5 5.5 11-12.5" fill="none" stroke="{GREEN}" stroke-width="2.4" stroke-linecap="round" stroke-linejoin="round"/>'
    ry = top + 254
    role, wide = chip(t, "Reviewer", left + 64, ry + 13, REVIEWER)
    panel = f'<rect x="{left}" y="{ry}" width="{right - left}" height="102" rx="11" fill="$CARD" stroke="{REVIEWER}" stroke-opacity=".5"/><circle cx="{left + 34}" cy="{ry + 38}" r="19" fill="{REVIEWER}" fill-opacity=".14" stroke="{REVIEWER}" stroke-opacity=".6"/>' + icon("eye", left + 24, ry + 28, 20, REVIEWER)
    panel += role + show(t.text("Approved. It can go to you.", left + 64, ry + 60, 15.5, 500), 4.3) + t.text("A no starts a fix run, twice at most.", left + 64, ry + 84, 13.5, 400, DUST)
    s += show(panel, 3.5)
    scenes.append(s)

    # 4. Back to main.
    scene[0] = 3
    s = icon("pr", left, top + 18, 18, GREEN) + t.text("Add CSV export", left + 27, top + 33, 18, 600) + t.text("pull request #78", right, top + 32, 13.5, 400, DUST, anchor="end")
    gy = top + 92
    graph = f'<path d="M{left} {gy + 60}H{right}" stroke="#3a3832" stroke-width="2"/><path class="draw" style="{when(0.4)}" pathLength="100" stroke-dasharray="100" d="M34 {gy + 60}C60 {gy + 60} 60 {gy} 86 {gy}H262" fill="none" stroke="url(#twig)" stroke-width="2.4"/>'
    graph += f'<path class="join" style="{when(4.6)}" pathLength="100" stroke-dasharray="100" d="M262 {gy}C286 {gy} 286 {gy + 60} 310 {gy + 60}" fill="none" stroke="{RED}" stroke-width="2.4"/><circle cx="34" cy="{gy + 60}" r="5.5" fill="{FAINT}"/>'
    graph += t.mono("agent/project-issue-412", 86, gy - 17, 13) + t.mono("main", left, gy + 84, 13)
    for x, colour, words, at in ((104, WRITER, "change", 1.0), (172, CHECKS, "checks", 1.4), (240, REVIEWER, "review", 1.8)):
        graph += show(f'<circle cx="{x}" cy="{gy}" r="6.5" fill="{colour}"/>' + t.text(words, x, gy + 25, 13, 400, DUST, anchor="middle"), at)
    graph += show(f'<circle cx="310" cy="{gy + 60}" r="7.5" fill="{RED}"/>' + t.text("merged", 310, gy + 85, 13.5, 500, PAPER, anchor="middle"), 5.1)
    s += graph
    sy = top + 206
    _, wide = chip(t, "agent:routine", 0, sy, BLUE, dot=False)
    label, _ = chip(t, "agent:routine", right - wide, sy, BLUE, dot=False)
    s += show(t.mono("+86", left, sy + 17, 14, GREEN, weight=500) + t.mono("−4", left + 36, sy + 17, 14, "#f85149", weight=500) + "".join(f'<rect x="{left + 64 + i * 13}" y="{sy + 7}" width="10" height="10" rx="2" fill="{GREEN if i < 4 else "#f85149"}"/>' for i in range(5)) + label, 0.9)
    by = sy + 46
    s += f'<path d="M{left} {by}H{right}" stroke="$LINE"/>'
    s += f'<g class="out" style="{when(4.6)}"><circle cx="{left + 6}" cy="{by + 26}" r="5" fill="{AMBER}"/>{t.text("Ready", left + 21, by + 31.4, 15, 600)}{t.text("checks and review passed", left + 72, by + 31.4, 14, 400, DUST)}</g>'
    s += f'<g class="in alt" style="{when(4.8)}"><circle cx="{left + 6}" cy="{by + 26}" r="5" fill="{GREEN}"/>{t.text("Merged", left + 21, by + 31.4, 15, 600)}{t.text("the branch is in main", left + 81, by + 31.4, 14, 400, DUST)}</g>'
    s += f'<g class="press" style="{when(4.2)};transform-origin:180px {by + 72}px"><rect x="{left}" y="{by + 50}" width="{right - left}" height="44" fill="{PAPER}"/>{t.text("Merge pull request", 180, by + 77.4, 15.5, 500, INK, anchor="middle")}</g>'
    s += f'<g transform="translate(232 {by + 70})"><g class="hand" style="{when(3.35)}">{HAND}</g></g>'
    scenes.append(s)

    body = rail + f'<rect x=".5" y="{top + .5}" width="{WIDE - 1}" height="{high - top - 1}" rx="14" fill="$PANEL" stroke="$LINE"/>'
    for i, s in enumerate(scenes):
        body += f'<g class="scene" style="animation-delay:{n(i * PART - LOOP)}s"{"" if i == 0 else " opacity=\"0\""}>{s}</g>'
    defs = (
        f'<linearGradient id="ends" gradientUnits="userSpaceOnUse" x1="0" x2="{WIDE}" y1="0" y2="0"><stop stop-color="#4a473f" stop-opacity="0"/><stop offset=".08" stop-color="#4a473f"/><stop offset=".92" stop-color="#4a473f"/><stop offset="1" stop-color="#4a473f" stop-opacity="0"/></linearGradient>'
        f'<linearGradient id="twig" gradientUnits="userSpaceOnUse" x1="32" x2="328" y1="0" y2="0"><stop stop-color="{WRITER}"/><stop offset=".65" stop-color="{REVIEWER}"/><stop offset="1" stop-color="{RED}"/></linearGradient>'
    )
    write("how-it-works-phone", high, "An issue gets a label, an agent writes the change, checks and a reviewer read it, and the pull request is merged", body, motion((px[0] + 30, px[1] - 12, px[2] - 50)), defs, t, wide=WIDE)


def agents_phone():
    t, high = Type(), 668
    spots = {
        "issue": (100, 60, PAPER, "Issue", "label agent", None, "right"), "planner": (300, 128, PLANNER, "Planner", "splits an epic", "tree", "under"),
        "writer": (100, 212, WRITER, "Writer", "writes the code", "pen", "right"), "checks": (100, 330, CHECKS, "Checks", "your own rules", "flask", "right"),
        "reviewer": (100, 448, REVIEWER, "Reviewer", "reads the diff", "eye", "right"), "pull": (100, 566, GREEN, "Pull request", "ready to merge", "pr", "right"),
        "triage": (300, 330, TRIAGE, "Triage", "sorts findings", "funnel", "under"), "sweep": (300, 490, SWEEP, "Night sweep", "finds problems", "moon", "under"),
    }
    wires = [
        ("M100 94V178", BLUE, 0, ""), ("M130 44C200 12 292 22 299 94", BLUE, 1.2, ""),
        ("M266 122C210 124 160 150 128 190", PLANNER, 2.0, ""), ("M267 133C216 140 172 164 132 198", PLANNER, 2.5, ""), ("M271 145C226 156 184 178 134 206", PLANNER, 3.0, ""),
        ("M100 246V296", WRITER, 0.9, ""), ("M100 364V414", CHECKS, 1.8, ""), ("M100 482V532", REVIEWER, 2.7, ""),
        ("M70 314C44 298 44 246 70 228", RED, 5.4, "fix"), ("M68 438C8 408 8 236 67 208", RED, 4.2, "fix"),
        ("M100 600C100 656 300 656 300 572", GREEN, 3.9, ""), ("M300 456V412", SWEEP, 5.2, ""), ("M276 306C250 270 250 214 249 176C246 128 180 96 128 84", TRIAGE, 6.4, ""),
    ]
    body = ""
    for path, colour, at, kind in wires:
        dash = ' stroke-dasharray="2 6"' if kind else ""
        body += f'<path d="{path}" fill="none" stroke="{colour}" stroke-opacity=".36" stroke-width="1.6" stroke-linecap="round"{dash}/>'
        body += f'<g fill="none" stroke-linecap="round" class="shot" style="animation-delay:{n(at - 8)}s"><path d="{path}" pathLength="100" stroke="{colour}" stroke-width="7" stroke-opacity=".25" stroke-dasharray="12 200"/><path d="{path}" pathLength="100" stroke="{colour}" stroke-width="2.6" stroke-dasharray="12 200"/></g>'
    for i, (key, (x, y, colour, name, job, sign, side)) in enumerate(spots.items()):
        body += f'<g class="node" style="animation-delay:{n(i * -0.9)}s;transform-origin:{x}px {y}px"><circle cx="{x}" cy="{y}" r="40" fill="{colour}" fill-opacity=".09"/></g><circle cx="{x}" cy="{y}" r="30" fill="$PANEL" stroke="{colour}" stroke-width="1.8"/>'
        body += brand("github", x - 14, y - 14, 28) if key == "issue" else icon(sign, x - 13, y - 13, 26, colour)
        if side == "right":
            body += t.text(name, x + 44, y - 2, 15.5, 600) + t.text(job, x + 44, y + 17, 13.5, 400, DUST)
        else:
            body += t.text(name, x, y + 54, 15.5, 600, anchor="middle") + t.text(job, x, y + 73, 13.5, 400, DUST, anchor="middle")
    body += t.text("Dotted lines are fix runs, twice at most.", 180, 658, 13.5, 400, DUST, anchor="middle")
    css = "@keyframes shot{0%{stroke-dashoffset:12;opacity:1}20%{stroke-dashoffset:-100;opacity:1}20.1%,to{stroke-dashoffset:-100;opacity:0}}.shot path{animation:shot 8s cubic-bezier(.4,.1,.5,1) infinite;animation-delay:inherit;stroke-dashoffset:-100}@keyframes node{50%{transform:scale(1.12)}}.node{animation:node 7s ease-in-out infinite}"
    write("agents-phone", high, "Five agent roles hand work to each other, from an issue to a pull request, and the night shift brings new issues", body, css, "", t, wide=WIDE)


if __name__ == "__main__":
    how_phone()
    agents_phone()
