"""The panel: its top bar and the page of one task, with the timeline of the attempt. The task and its repository are made up."""
from scenes import *  # noqa: F403

# Seconds from the start of the attempt. The axis ends with the last delivery.
TOTAL = 411
STAGES = [("Agent", 0, 168, DUST), ("Checks", 168, 254, CHECKS), ("Review", 254, 392, DUST), ("Gate", 392, 393, DUST)]
DELIVERIES = [("Push", 396, 402), ("Pull request", 402, 405), ("Labels", 405, 407), ("Labels", 407, 409), ("Comment", 409, 411)]
RUNS = [("The agent writes", 1, 166, WRITER), ("A second agent reviews", 255, 391, REVIEWER)]
STEPS = [
    ("Workspace", 3, 17, WRITER), ("Agent", 17, 153, WRITER), ("Document", 153, 154, WRITER), ("Commit", 154, 158, WRITER),
    ("Secret scan", 158, 163, WRITER), ("Finish", 163, 165, WRITER), ("Agent", 257, 389, REVIEWER),
]
# The sandbox of an agent step: seconds until it is ready and until its first output.
BOOTS = {17: (9, 14), 257: (8, 13)}
NAMED_STEPS, NAMED_DELIVERIES = ("Workspace", "Agent", "Commit", "Secret scan"), ("Push", "Pull request")
TITLE = "The panel shows a task that is ready for your merge, with the timeline of its stages, runs and steps"
PHONE_TITLE = "The panel shows its top bar and the timeline of an attempt with its stages, runs and steps"

CSS = "@keyframes grow{from{transform:scaleX(0)}}.g{animation:grow linear backwards}@keyframes come{from{opacity:0}}.c{animation:come .4s ease-out backwards}"
DEFS = (
    f'<radialGradient id="red"><stop stop-color="{RED}" stop-opacity=".7"/><stop offset="1" stop-color="{RED}" stop-opacity="0"/></radialGradient>'
    f'<radialGradient id="blue"><stop stop-color="{BLUE}" stop-opacity=".7"/><stop offset="1" stop-color="{BLUE}" stop-opacity="0"/></radialGradient>'
    f'<pattern id="boot" width="6" height="6" patternUnits="userSpaceOnUse" patternTransform="rotate(45)"><rect x="3" width="3" height="6" fill="{INK}" fill-opacity=".6"/></pattern>'
)


def clock(seconds):
    return f"{seconds // 60}:{seconds % 60:02d}"


def moment(seconds):
    """When the growing reaches a second of the attempt. The whole attempt takes six seconds to draw."""
    return 0.5 + seconds / TOTAL * 6


def shown(body, seconds):
    return f'<g class="c" style="animation-delay:{n(moment(seconds), 2)}s">{body}</g>'


def gear(x, y):
    points = []
    for tooth in range(8):
        for turn, far in ((-0.3, 7), (-0.17, 9.6), (0.17, 9.6), (0.3, 7)):
            angle = (tooth + turn) * math.pi / 4
            points.append(f"{n(x + far * math.cos(angle))} {n(y + far * math.sin(angle))}")
    hole = f"M{n(x - 3)} {n(y)}a3 3 0 1 0 6 0a3 3 0 1 0-6 0"
    return f'<path d="M{"L".join(points)}Z{hole}" fill="{DUST}" fill-rule="evenodd"/>'


def top_bar(t, wide, logo, rows, size):
    """The mark, the seven tabs and the gear. `rows` gives the tabs of each line with its left edge and its middle."""
    x, y = logo
    body = f'<circle cx="{x - 4}" cy="{y}" r="15" fill="url(#red)"/><circle cx="{x + 4}" cy="{y}" r="15" fill="url(#blue)"/>'
    body += f'<circle cx="{x}" cy="{y}" r="8" fill="$GROUND" stroke="{VIOLET}" stroke-width="2"/>' + t.text("CADE", x + 18, y + 6, 17, 600, spacing=0.04)
    body += gear(wide - 28, y)
    for names, left, middle, gap in rows:
        for name in names:
            long = t.width(name, size)
            body += t.text(name, left, middle + 5, size, 400, PAPER if name == "Tasks" else DUST)
            if name == "Decisions":
                body += f'<rect x="{n(left + long + 6)}" y="{middle - 9}" width="18" height="18" rx="9" fill="{AMBER}"/>'
                body += t.text("1", left + long + 15, middle + 4.6, 13, 600, INK, anchor="middle")
                long += 24
            if name == "Tasks":
                body += f'<path d="M{n(left)} {middle + 16}h{n(long)}" stroke="{PAPER}" stroke-width="2"/>'
            left += long + gap
    return body


def bar(x, width, start, end, y, high, look, round_=5):
    """One bar of the timeline, placed as the client places it, with a smallest width of 3."""
    long = max(3, (end - start) / TOTAL * width)
    left = min(x + start / TOTAL * width, x + width - long)
    style = f"transform-origin:{n(left)}px 0;animation-delay:{n(moment(start), 2)}s;animation-duration:{n(max(0.2, (end - start) / TOTAL * 6), 2)}s"
    return f'<rect class="g" style="{style}" x="{n(left)}" y="{n(y)}" width="{n(long)}" height="{high}" rx="{n(min(round_, long / 2))}" {look}/>'


def tinted(colour, fill=0.18):
    return f'fill="{colour}" fill-opacity="{fill}" stroke="{colour}" stroke-opacity=".6"'


def spread(anchors, widths, low, high, gap=10):
    """Middles for labels in one row, as near to their anchors as the neighbours and the two ends allow."""
    middles, edge = [], low
    for anchor, wide in zip(anchors, widths):
        middles.append(max(anchor, edge + wide / 2))
        edge = middles[-1] + wide / 2 + gap
    edge = high
    for i in range(len(middles) - 1, -1, -1):
        middles[i] = min(middles[i], edge - widths[i] / 2)
        edge = middles[i] - widths[i] / 2 - gap
    return middles


def names(t, x, width, bars, row, edge, leader, size):
    """Names in a row outside a lane, each with a line to its bar. `edge` is the side of the lane the lines start from."""
    anchors = [x + (start + end) / 2 / TOTAL * width for _, start, end, *_ in bars]
    middles = spread(anchors, [t.width(name, size) for name, *_ in bars], x, x + width)
    body = ""
    for (name, start, *_), anchor, middle in zip(bars, anchors, middles):
        line = f'<path d="M{n(anchor)} {n(edge)}L{n(middle)} {n(leader)}" stroke="{DUST}" stroke-opacity=".45"/>'
        body += shown(line + t.text(name, middle, row, size, 400, DUST, anchor="middle"), start)
    return body


def label(t, words, x, width, start, end, y, size):
    """A name inside a bar. A bar that is too narrow for one line gets two."""
    room, lines = (end - start) / TOTAL * width - 10, [words]
    if t.width(words, size) > room:
        parts = words.split(" ")
        lines = [" ".join(parts[:2]), " ".join(parts[2:])]
    left = x + start / TOTAL * width + 7
    return shown("".join(t.text(line, left, y + i * 16, size) for i, line in enumerate(lines)), start)


def timeline(t, x, width, top, run_high, size=13):
    """The three lanes with the axis under them. Returns the drawing and where it ends."""
    first, second, third = top + 30, top + 60, top + 64 + run_high
    body = names(t, x, width, [d for d in DELIVERIES if d[0] in NAMED_DELIVERIES], top + 12, first - 2, top + 17, size)
    for name, start, end, colour in STAGES:
        body += bar(x, width, start, end, first, 26, tinted(colour))
        if name != "Gate":
            body += label(t, name, x, width, start, end, first + 17.6, size)
    for _, start, end in DELIVERIES:
        body += bar(x, width, start, end, first + 0.5, 25, f'fill="none" stroke="{PAPER}" stroke-opacity=".7" stroke-dasharray="3 2"')
    for name, start, end, colour in RUNS:
        body += bar(x, width, start, end, second, run_high, tinted(colour))
        two = t.width(name, size) > (end - start) / TOTAL * width - 10
        body += label(t, name, x, width, start, end, second + run_high / 2 + (-3.4 if two else 4.6), size)
    for _, start, end, colour in STEPS:
        body += bar(x, width, start, end, third, 10, f'fill="{colour}" fill-opacity=".55"', 3)
    for start, (ready, first_output) in BOOTS.items():
        left = x + start / TOTAL * width
        boot = f'<rect x="{n(left)}" y="{third}" width="{n(ready / TOTAL * width)}" height="10" fill="url(#boot)"/>'
        boot += f'<path d="M{n(left + first_output / TOTAL * width)} {third - 2}v14" stroke="{PAPER}"/>'
        body += shown(boot, start + first_output)
    body += names(t, x, width, [s for s in STEPS if s[0] in NAMED_STEPS], third + 34, third + 12, third + 21, size)
    axis = third + 46
    body += f'<path d="M{x} {axis}h{width}" stroke="$LINE"/>' + t.mono("14:02", x, axis + 20, 13) + t.mono(clock(TOTAL), x + width, axis + 20, 13, anchor="end")
    return body, axis + 28


def box(t, x, y, wide, high, left):
    body = f'<rect x="{x}" y="{y}" width="{wide}" height="{n(high)}" rx="14" fill="$PANEL" stroke="$LINE"/>'
    return body + t.text("Attempt 1", left, y + 30, 18, 500) + t.text("started at 14:02", left + 10 + t.width("Attempt 1", 18, 500), y + 30, 14, 400, DUST)


def table_link(t, right, y):
    long = t.width("Show the table", 13.5)
    return t.text("Show the table", right, y, 13.5, anchor="end") + f'<path d="M{n(right - long)} {y + 4}h{n(long)}" stroke="{FAINT}"/>'


def rows(t, x, right, y):
    """The runs of the attempt. A line of the checks has no time and no cost."""
    body = ""
    lines = (
        ("pen", WRITER, RUNS[0], "Changes committed", "$0.86"), ("flask", CHECKS, ("The checks run",), "Passed", ""),
        ("eye", REVIEWER, RUNS[1], "Approved", "$0.31"),
    )
    for i, (sign, colour, (name, *span), result, cost) in enumerate(lines):
        top = y + i * 46
        body += f'<path d="M{x} {top}H{right}" stroke="$LINE"/><circle cx="{x + 14}" cy="{top + 23}" r="13" fill="{colour}" fill-opacity=".14" stroke="{colour}" stroke-opacity=".6"/>'
        body += icon(sign, x + 6, top + 15, 16, colour) + t.text(name, x + 40, top + 28, 15, 500) + t.text(result, x + 340, top + 28, 14, 400, DUST)
        if span:
            body += t.mono(clock(span[1] - span[0]), right - 84, top + 28, 13, anchor="end") + t.mono(cost, right, top + 28, 13, anchor="end")
    return body


def panel():
    t, high = Type(), 538
    body = f'<rect x=".5" y=".5" width="{W - 1}" height="{high - 1}" rx="14" fill="$GROUND" stroke="$LINE"/><path d="M1 56H{W - 1}" stroke="$LINE"/>'
    body += top_bar(t, W, (30, 28), [(("Now", "Decisions", "Agents", "Night", "Tasks", "Repositories", "Statistics"), 128, 28, 26)], 14.5)
    body += t.text("Add CSV export", 24, 100, 30, 400, spacing=-0.025)
    body += chip(t, "Ready for your merge", 44 + t.width("Add CSV export", 30, spacing=-0.025), 79, GREEN)[0]
    body += t.text("acme/billing-api, issue #412", 24, 126, 14, 400, DUST)
    lanes, end = timeline(t, 30, W - 60, 204, 26)
    body += box(t, 14, 144, W - 28, high - 158, 30)
    body += t.text("Stages on top, their runs and steps below", 30, 192, 13.5, 400, DUST) + table_link(t, W - 30, 192) + lanes
    body += rows(t, 30, W - 30, end + 4)
    write("panel", high, TITLE, body, CSS, DEFS, t)


def panel_phone():
    t, wide, high = Type(), 360, 390
    body = f'<rect x=".5" y=".5" width="{wide - 1}" height="{high - 1}" rx="14" fill="$GROUND" stroke="$LINE"/><path d="M1 110H{wide - 1}" stroke="$LINE"/>'
    lines = [(("Now", "Decisions", "Agents", "Night"), 22, 58, 30), (("Tasks", "Repositories", "Statistics"), 22, 88, 30)]
    body += top_bar(t, wide, (30, 26), lines, 14)
    lanes, end = timeline(t, 22, wide - 44, 198, 38)
    body += box(t, 10, 122, wide - 20, end - 114, 22)
    body += t.text("Stages on top, their runs and steps below", 22, 172, 13, 400, DUST) + table_link(t, wide - 22, 192) + lanes
    write("panel-phone", high, PHONE_TITLE, body, CSS, DEFS, t, wide=wide)


if __name__ == "__main__":
    panel()
    panel_phone()
