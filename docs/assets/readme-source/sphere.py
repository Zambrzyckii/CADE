"""The network: a turning ball where every dot is one run of an agent, with you in the middle."""
import itertools

from scenes import *  # noqa: F403

TURN = 60.0


def shell(cuts):
    """The corners and edges of an icosahedron whose faces are cut into cuts x cuts triangles, with a corner on top."""
    lat = math.atan(0.5)
    base = [(0, 0, 1)] + [(math.cos(lat) * math.cos(k * 1.2566), math.cos(lat) * math.sin(k * 1.2566), math.sin(lat)) for k in range(5)]
    base += [(math.cos(lat) * math.cos(k * 1.2566 + 0.6283), math.cos(lat) * math.sin(k * 1.2566 + 0.6283), -math.sin(lat)) for k in range(5)] + [(0, 0, -1)]
    near = lambda a, b: math.dist(base[a], base[b]) < 1.2
    spots, edges = {}, set()
    for a, b, c in itertools.combinations(range(12), 3):
        if not (near(a, b) and near(b, c) and near(a, c)):
            continue
        grid = {}
        for i in range(cuts + 1):
            for j in range(cuts + 1 - i):
                p = [(base[a][m] * (cuts - i - j) + base[b][m] * i + base[c][m] * j) / cuts for m in range(3)]
                long = math.hypot(*p)
                grid[i, j] = spots.setdefault(tuple(round(v / long, 4) + 0.0 for v in p), len(spots))
        for (i, j), one in grid.items():
            for other in ((i + 1, j), (i, j + 1), (i + 1, j - 1)):
                if other in grid:
                    edges.add(tuple(sorted((one, grid[other]))))
    return list(spots), sorted(edges)


def network(phone=False):
    dice, t = seeded(7), Type()
    wide, high = (360, 566) if phone else (W, 540)
    cx, cy, radius, tilt, halo = (180, 172, 124, 0.36, 44) if phone else (566, 270, 208, 0.36, 56)
    dots, edges = shell(3)

    def place(point, turned, reach=1.0):
        x, y, z = point
        c, s = math.cos(turned), math.sin(turned)
        x, y = x * c - y * s, x * s + y * c
        up, out = z * math.cos(tilt) - y * math.sin(tilt), y * math.cos(tilt) + z * math.sin(tilt)
        near = 1 + out * 0.12
        return x * radius * reach * near, -up * radius * reach * near, out

    kinds = [("Writer", WRITER, 30), ("Checks", CHECKS, 22), ("Reviewer", REVIEWER, 20), ("Planner", PLANNER, 6), ("Night sweep", SWEEP, 6), ("Triage", TRIAGE, 8)]
    pool = [colour for _, colour, count in kinds for _ in range(count)]
    dice.shuffle(pool)

    # The cage looks the same after a fifth of a turn, so its film is only that long.
    steps, film = 10, []
    for k in range(steps + 1):
        turned = k / steps * 2 * math.pi / 5
        flat = [place(p, turned) for p in dots]
        film.append("".join(f"M{n(flat[a][0], 0)} {n(flat[a][1], 0)}L{n(flat[b][0], 0)} {n(flat[b][1], 0)}" for a, b in edges).replace(" -", "-"))
    # After a fifth of a turn the lines have changed places among each other, so the film jumps from its last picture to the same first one.
    body = stars(seeded(3), 40 if phone else 120, wide, 340 if phone else high, lambda x, y: (math.hypot(x - cx, y - cy) > radius + 34) * smooth(0, 60, min(x, wide - x, y, high - y)) * (phone or not (x < 250 and 90 < y < 460)))
    body += f'<g transform="translate({cx} {cy}) rotate(-10)"><circle r="{radius + halo}" fill="url(#rim)"/><g class="haze"><g transform="scale({n(radius / 208, 2)})"><circle cx="-60" cy="40" r="150" fill="url(#h1)"/><circle cx="70" cy="-20" r="160" fill="url(#h2)"/><circle cx="0" cy="-70" r="140" fill="url(#h3)"/></g></g>'
    body += f'<path class="still" d="{film[0]}" fill="none" stroke="#cfd6ff" stroke-opacity=".13" stroke-width=".8"/><path class="film" d="{film[0]}" fill="none" stroke="#cfd6ff" stroke-opacity=".13" stroke-width=".8"><animate attributeName="d" dur="{TURN / 5}s" repeatCount="indefinite" values="{";".join(film)}"/></path>'

    # Threads from the core to the shell, bent in space, one film for each colour.
    picked = [i for i in range(len(dots))]
    dice.shuffle(picked)
    frames = 40
    for colour in (WRITER, REVIEWER, RED):
        mine = [picked.pop() for _ in range(11 if phone else 17)]
        bends = []
        for i in mine:
            side = [dice.gauss(0, 0.34) for _ in range(3)]
            bends.append((dots[i], tuple(dots[i][m] * 0.5 + side[m] for m in range(3))))
        film = []
        for k in range(frames + 1):
            turned, path = k / frames * 2 * math.pi, ""
            for end, bend in bends:
                bx, by, _ = place(bend, turned)
                ex, ey, _ = place(end, turned)
                path += f"M0 0Q{n(bx, 0)} {n(by, 0)} {n(ex, 0)} {n(ey, 0)}"
            film.append(path.replace(" -", "-"))
        body += f'<path class="still" d="{film[0]}" fill="none" stroke="{colour}" stroke-opacity=".3" stroke-width=".9"/><path class="film" d="{film[0]}" fill="none" stroke="{colour}" stroke-opacity=".3" stroke-width=".9"><animate attributeName="d" dur="{TURN}s" repeatCount="indefinite" values="{";".join(film)}"/></path>'
        # Impulses: a streak that shoots along a thread and a flash where it lands.
        for end, bend in bends[:3 if phone else 5]:
            begin, size = dice.random() * 6, 7
            xs, ys, rounds = [], [], 10
            for shot in range(rounds):
                for k in range(size):
                    u = k / (size - 1)
                    turned = ((begin + shot * TURN / rounds + u * 0.8) / TURN) * 2 * math.pi
                    bx, by, _ = place(bend, turned)
                    ex, ey, _ = place(end, turned)
                    xs.append(n(2 * u * (1 - u) * bx + u * u * ex, 0))
                    ys.append(n(2 * u * (1 - u) * by + u * u * ey, 0))
            times = [(begin + shot * TURN / rounds + k / (size - 1) * 0.8) / TURN for shot in range(rounds) for k in range(size)]
            shown, marks = ["0"], ["0"]
            for shot in range(rounds):
                a = (begin + shot * TURN / rounds) / TURN
                for offset, value in ((0, "0"), (0.12, "1"), (0.8, "1"), (1.1, "0")):
                    shown.append(value)
                    marks.append(n(a + offset / TURN, 4))
            shown.append("0"), marks.append("1")
            keys = ";".join(["0"] + [n(v, 4) for v in times] + ["1"])
            anim = lambda name, values: f'<animate attributeName="{name}" dur="{TURN}s" repeatCount="indefinite" keyTimes="{keys}" values="{";".join([values[0]] + values + [values[-1]])}"/>'
            fade = f'<animate attributeName="opacity" dur="{TURN}s" repeatCount="indefinite" keyTimes="{";".join(marks)}" values="{";".join(shown)}"/>'
            body += f'<circle class="film" r="8" fill="{colour}" fill-opacity=".35" opacity="0">{anim("cx", xs)}{anim("cy", ys)}{fade}</circle><circle class="film" r="2.4" fill="#fff" opacity="0">{anim("cx", xs)}{anim("cy", ys)}{fade}</circle>'

    # Dots on one latitude share one path and start at different moments of it.
    rows, css = {}, ""
    for i, point in enumerate(dots):
        rows.setdefault(round(point[2], 3), []).append(i)
    for row, (z, members) in enumerate(sorted(rows.items())):
        flat = math.sqrt(max(0, 1 - z * z))
        frames_css = ""
        for k in range(25):
            x, y, out = place((flat, 0, z), k / 24 * 2 * math.pi)
            frames_css += f"{n(k / 24 * 100, 2)}%{{transform:translate({n(x)}px,{n(y)}px) scale({n(0.78 + 0.34 * out, 2)});opacity:{n(0.52 + 0.48 * out, 2) if out > -1 else 0}}}"
        css += f"@keyframes r{row}{{{frames_css}}}.r{row}{{animation:r{row} {n(TURN)}s linear infinite}}"
        for i in members:
            start = math.atan2(dots[i][1], dots[i][0]) / (2 * math.pi) % 1
            big = (3.1 + 2.9 * dice.random() ** 2) * (0.76 if phone else 1)
            x, y, _ = place(dots[i], 0)
            body += f'<g class="r{row}" style="animation-delay:{n(-start * TURN, 2)}s;transform:translate({n(x)}px,{n(y)}px)"><circle r="{n(big * 2.5)}" fill="{pool[i % len(pool)]}" fill-opacity=".16"/><circle r="{n(big)}" fill="{pool[i % len(pool)]}"/><circle r="{n(big * .42)}" fill="#fff" fill-opacity=".85"/></g>'
    body += "</g>"
    # You, the core.
    body += f'<g transform="translate({cx} {cy})"><circle r="46" fill="url(#sun)" class="pulse"/>'
    for i, turned in enumerate((0, 60, 120)):
        body += f'<g transform="rotate({turned + 14})"><g class="hoop" style="animation-delay:{n(-i * 2.1)}s"><ellipse rx="25" ry="10" fill="none" stroke="{AMBER}" stroke-width="1.3" stroke-opacity=".85"/></g></g>'
    body += f'<circle r="7" fill="#fff3d0"/>{t.text("You", 0, 52, 15, 600, anchor="middle")}</g>'

    legend = kinds + [("You, the owner", AMBER, 0)]
    for i, (name, colour, _) in enumerate(legend):
        x, y = (24 + 172 * (i % 2), 372 + i // 2 * 30) if phone else (24, 150 + i * 31)
        body += f'<circle cx="{x + 7}" cy="{y - 5}" r="9" fill="{colour}" fill-opacity=".2"/><circle cx="{x + 7}" cy="{y - 5}" r="4.5" fill="{colour}"/>' + t.text(name, x + 26, y, 15.5, 500)
    y = 450 if phone else 336
    if not phone:
        body += t.text("What the dots are", 24, 116, 14, 400, DUST)
    wire = [
        (PLANNER, "Planner", WRITER, "Writer", "part 2 of the epic"), (WRITER, "Writer", CHECKS, "Checks", "here is my commit"),
        (CHECKS, "Checks", REVIEWER, "Reviewer", "all of them pass"), (REVIEWER, "Reviewer", WRITER, "Writer", "one case is missing"),
        (SWEEP, "Sweep", TRIAGE, "Triage", "five findings tonight"), (REVIEWER, "Reviewer", AMBER, "You", "ready for your merge"),
    ]
    body += t.text("On the wire", 24, y + 48, 14, 400, DUST)
    long = 3.2 * len(wire)
    for i, (one, a, two, b, words) in enumerate(wire):
        line = t.runs([(a, one), (" to ", DUST), (b, two)], 24, y + 74, 15.5, 500) + t.text(words, 24, y + 96, 14.5, 400, DUST)
        body += f'<g class="wire" style="animation-delay:{n(i * 3.2 - long)}s"{"" if i == 0 else " opacity=\"0\""}>{line}</g>'
    share = 100 / len(wire)
    css = STAR_CSS + css + (
        f"@keyframes wire{{0%{{opacity:0;transform:translateY(8px)}}{n(share * .12, 2)}%,{n(share * .9, 2)}%{{opacity:1;transform:none}}{n(share, 2)}%,to{{opacity:0;transform:translateY(-6px)}}}}.wire{{animation:wire {n(long)}s linear infinite}}"
        "@keyframes hoop{50%{transform:scaleY(.25)}}.hoop{animation:hoop 6s ease-in-out infinite}@keyframes pulse{50%{opacity:.6}}.pulse{animation:pulse 3s ease-in-out infinite}"
        "@keyframes haze{to{transform:rotate(1turn)}}.haze{animation:haze 70s linear infinite}"
        ".still{display:none}@media (prefers-reduced-motion:reduce){.still{display:inline}.film{display:none}}"
    )
    glow = lambda name, colour, power: f'<radialGradient id="{name}"><stop stop-color="{colour}" stop-opacity="{power}"/><stop offset=".5" stop-color="{colour}" stop-opacity="{power / 3:.3f}"/><stop offset="1" stop-color="{colour}" stop-opacity="0"/></radialGradient>'
    edge = radius / (radius + halo)
    defs = glow("h1", BLUE, 0.17) + glow("h2", RED, 0.17) + glow("h3", VIOLET, 0.19) + glow("sun", AMBER, 0.65)
    defs += f'<linearGradient id="side"><stop stop-color="{RED}"/><stop offset=".5" stop-color="{VIOLET}"/><stop offset="1" stop-color="{BLUE}"/></linearGradient><radialGradient id="ringed"><stop offset="{edge - .1:.3f}" stop-color="#fff" stop-opacity="0"/><stop offset="{edge + .03:.3f}" stop-color="#fff" stop-opacity=".34"/><stop offset="1" stop-color="#fff" stop-opacity="0"/></radialGradient><mask id="ringmask" maskUnits="userSpaceOnUse" x="-300" y="-300" width="600" height="600"><circle r="{radius + halo}" fill="url(#ringed)"/></mask>'
    body = body.replace(f'<circle r="{radius + halo}" fill="url(#rim)"/>', f'<circle r="{radius + halo}" fill="url(#side)" mask="url(#ringmask)"/>')
    write("network-phone" if phone else "network", high, "A turning sphere of agent runs that hand work to each other, with you in the middle", body, css, defs, t, wide=wide)


if __name__ == "__main__":
    network()
    network(phone=True)
