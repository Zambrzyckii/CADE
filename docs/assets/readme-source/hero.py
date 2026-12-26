"""The top of the README: the black hole of cade.team with the turning headline, and the parts that share its light."""
import base64
import math
import subprocess

import cairo

from kit import *  # noqa: F403

WARM = [((232, 44, 84), (255, 138, 150)), ((132, 72, 240), (200, 166, 255)), ((44, 104, 255), (154, 194, 255))]


def tone(at, bright):
    at = max(0, min(1, at)) * 2
    k = min(1, int(at))
    mix, hot = at - k, smooth(0.55, 1, bright)
    part = lambda a, b, c: a[c] + (b[c] - a[c]) * mix
    glow0, hot0, glow1, hot1 = *WARM[k], *WARM[k + 1]
    return [min(255, (7, 6, 4)[c] + bright * (part(glow0, glow1, c) * (1 - hot) + part(hot0, hot1, c) * hot)) for c in range(3)]


def lit(u, v, tip):
    """The light of the page: a ring of one thickness, and two wings that end in a point at `tip` radii."""
    r2 = u * u + v * v
    if r2 < 0.46:
        return 0
    side = smooth(0.3, 0.92, u * u / r2)
    amp = 1.12 + 1.35 * side
    if r2 < 1:
        q, top = (1 - r2) / 0.254, min(1, amp)
    else:
        thin = max(0.012, 0.186 * (1 - abs(u) / tip))
        q, top = v * (1 - 1 / r2) / (0.42 * (1 - side) + thin * side), amp
    value = min(1, top / (1 + q * q * 0.25) ** 4)
    if r2 < 0.7225:
        value *= smooth(0.46, 0.7225, r2)
    return value


def light(name, wide, high, radius, cx, cy, tip, across, scale=0.6, edge=210):
    """The light as a small see-through picture. It is soft, so it can be stretched without showing."""
    dice = seeded(11)
    cols, rows = round(wide * scale), round(high * scale)
    data = bytearray()
    for py in range(rows):
        y = (py + 0.5) / rows * high
        for px in range(cols):
            x = (px + 0.5) / cols * wide
            u, v = (x - cx) / radius, (y - cy) / radius
            bright = lit(u, v, tip)
            bright *= min(1, x / edge, (wide - x) / edge) ** 0.8 * smooth(0, 46, y) * smooth(0, 46, high - y)
            level = max(0, min(255, bright * 255 + (dice.random() - 0.5) * 5 * min(1, bright * 6)))
            red, green, blue = tone(0.5 + u * across, max(level, 51) / 255)
            data += bytes((int(red), int(green), int(blue), int(min(1, level / 51) * 255)))
    webp = HERE / f"{name}.webp"
    subprocess.run(
        ["ffmpeg", "-y", "-loglevel", "error", "-f", "rawvideo", "-pix_fmt", "rgba", "-s", f"{cols}x{rows}", "-i", "-", "-frames:v", "1", "-c:v", "libwebp", "-quality", "88", "-pix_fmt", "yuva420p", str(webp)],
        input=bytes(data), check=True,
    )
    return "data:image/webp;base64," + base64.b64encode(webp.read_bytes()).decode()


def streams(dice, radius, cx, cy, count, tip):
    """Hairs of light that run along the lines of a flow around the hole."""
    out = []
    for i in range(count):
        high, side = 0.02 + dice.random() ** 1.3 * 0.42, 1 if i % 2 else -1
        first = math.atan2(high, tip * 1.05)
        points = []
        for k in range(41):
            u = k / 40
            angle = first + (math.pi - 2 * first) * (u - math.sin(6.2832 * u) * 0.0955)
            pull = high / math.sin(angle)
            r = (pull + math.sqrt(pull * pull + 4)) / 2
            points.append((cx - radius * r * math.cos(angle), cy + side * radius * r * math.sin(angle)))
        path = "M" + " ".join(f"{n(x)} {n(y)}" for x, y in points)
        long, pace, start = 0.07 + dice.random() * 0.16, 7 + dice.random() * 9, dice.random()
        out.append(
            f'<path d="{path}" pathLength="1" stroke-dasharray="{n(long, 3)} 2" stroke-dashoffset="{n(0.25 - start * 1.25, 2)}" opacity="{n(0.16 + 0.36 * dice.random(), 2)}" '
            f'style="animation-duration:{n(pace)}s;animation-delay:-{n(start * pace)}s"/>'
        )
    return "".join(out)


STREAM_CSS = "@keyframes run{from{stroke-dashoffset:.25}to{stroke-dashoffset:-1}}.run path{animation:run 9s linear infinite}"
SPECTRUM = f'<linearGradient id="hue" gradientUnits="userSpaceOnUse" x1="150" x2="688" y1="0" y2="0"><stop stop-color="#ffb3bd"/><stop offset=".5" stop-color="#e0ccff"/><stop offset="1" stop-color="#c2d8ff"/></linearGradient>'
GRAIN = '<pattern id="grain" width="4" height="4" patternUnits="userSpaceOnUse"><circle cx="1" cy="1" r=".85" fill="#000" fill-opacity=".42"/></pattern>'


def scatter(words, size, count, dice):
    """Points inside the letters of a line, from left to right."""
    type_ = Type()
    wide = type_.width(words, size)
    surface = cairo.ImageSurface(cairo.FORMAT_A8, math.ceil(wide) + 8, 60)
    ctx = cairo.Context(surface)
    _, layout = type_._layout(words, size, 400, SANS, -0.03)
    ctx.move_to(4, 42 - layout.get_baseline() / Pango.SCALE)
    PangoCairo.show_layout(ctx, layout)
    surface.flush()
    pixels, stride, found = surface.get_data(), surface.get_stride(), []
    for y in range(60):
        for x in range(surface.get_width()):
            if pixels[y * stride + x] > 120:
                found.append((x + dice.random() - 4 - type_.width(words, size, spacing=-0.03) / 2, y + dice.random() - 42))
    dice.shuffle(found)
    return sorted(found[i % len(found)] for i in range(count))


def hero(name="hero", wide=W, high=600, radius=226, cy=304, word=60, line=36, rows=(268, 322, 364), corners=True, count=380, sky=210, hairs=46, across=0.29, scale=0.6, edge=210):
    dice, type_ = seeded(11), Type()
    cx, tip = wide / 2, wide / 2 / radius * 1.02
    glow = light(name, wide, high, radius, cx, cy, tip, across, scale, edge)
    body = stars(dice, sky, wide, high, lambda x, y: (1 - lit((x - cx) / radius, (y - cy) / radius, tip)) ** 8 * (math.hypot(x - cx, y - cy) > radius))
    body += f'<g class="breath"><use href="#light"/><rect width="{n(wide)}" height="{high}" fill="url(#grain)" mask="url(#lit)"/></g>'
    body += f'<g class="run" fill="none" stroke="url(#hue)" stroke-width=".8" stroke-linecap="round" mask="url(#fade)">{streams(dice, radius, cx, cy, hairs, tip)}</g>'
    small = dict(size=10, fill="#fff", weight=500)
    corner = [
        ("start", 24, 34, ["Agent run", "Sandbox / per run", "Queue", "Poll"]),
        ("start", 150, 34, ["5 roles / 1 worker", "4 GiB / 2 CPUs", "2 slots", "every 2 s"]),
        ("end", 814, 34, ["RA 17h 45m 40.04s", "Dec -29° 00' 28.1\"", "Sgr A*"]),
        ("start", 24, 556, ["Speed 0.288 c", "86,340 km/s", "Lease 60 s"]),
        ("end", 814, 556, ["Egress: allowlist only", "Night 01:00 to 05:00 UTC", "Fig. II"]),
    ]
    if corners:
        body += '<g opacity=".52">' + "".join(
            type_.mono(text.upper(), x, y + i * 12.5, anchor=anchor, **small) for anchor, x, y, lines in corner for i, text in enumerate(lines)
        ) + "</g>"
    body += type_.text("CADE", cx, rows[0], word, 600, anchor="middle", spacing=0.01)
    body += type_.text("Software factory for", cx, rows[1], line, 400, anchor="middle", spacing=-0.03)
    phrases = ["your open issues", "the night shift", "the small fixes", "your backlog"]
    long, share = 19.2, 100 / len(phrases)
    clouds = [scatter(p, line, count, dice) for p in phrases]
    for i, phrase in enumerate(phrases):
        words = phrase.split(" ")
        colours = [RED, BLUE] if len(words) == 2 else [RED, VIOLET, BLUE]
        # Letters are placed as one line, so the gaps match the headline above.
        parts = []
        at = cx - type_.width(phrase, line, spacing=-0.03) / 2
        for part, colour in zip(words, colours):
            parts.append(type_.text(part, at, rows[2], line, 400, colour, spacing=-0.03))
            at += type_.width(part + " ", line, spacing=-0.03)
        body += f'<g class="say" style="animation-delay:{n(i * long / 4 - long)}s"{"" if i == 0 else " opacity=\"0\""}>{"".join(parts)}</g>'
    inks = [tuple(int(c[i : i + 2], 16) for i in (1, 3, 5)) for c in (RED, VIOLET, BLUE)]
    dust = []
    for i in range(count):
        at = i / count * 2
        k = min(1, int(at))
        shade = "".join(f"{round(inks[k][c] + (inks[k + 1][c] - inks[k][c]) * (at - k)):02x}" for c in range(3))
        spots = [cloud[i] for cloud in clouds]
        style = ""
        for p in range(4):
            (ax, ay), (bx, by) = spots[p], spots[(p + 1) % 4]
            mx, my = (ax + bx) / 2 + (dice.random() - 0.5) * line * 1.7, ((dice.random() + dice.random() - 1) - 0.35) * line * 0.95
            style += f"--{'abcd'[p]}:{n(ax)}px,{n(ay)}px;--{'efgh'[p]}:{n(mx)}px,{n(my)}px;"
        dust.append(f'<circle r=".95" fill="#{shade}" style="{style}animation-delay:{n(-long + dice.random() * 0.25 + i / count * 0.35, 2)}s"/>')
    body += f'<g class="dust" transform="translate({n(cx)} {rows[2]})">{"".join(dust)}</g>'
    frames = ""
    for p in range(4):
        end = share * (p + 1)
        frames += f"{n(end - share if p else 0, 2)}%,{n(end - 6.6, 2)}%{{transform:translate(var(--{'abcd'[p]}));animation-timing-function:cubic-bezier(.5,0,.75,.6)}}"
        frames += f"{n(end - 4.4, 2)}%{{transform:translate(var(--{'efgh'[p]}));animation-timing-function:cubic-bezier(.25,.4,.4,1)}}"
        frames += f"{n(end - 1.8, 2)}%{{transform:translate(var(--{'bcda'[p]}))}}"
    frames += "to{transform:translate(var(--a))}"
    shows = "".join(f"{n(share * p + 17.2, 2)}%{{opacity:0}}{n(share * p + 18, 2)}%,{n(share * p + 22.8, 2)}%{{opacity:1}}{n(share * p + 24.6, 2)}%{{opacity:0}}" for p in range(4))
    css = (
        STAR_CSS + STREAM_CSS
        + "@keyframes breath{from{opacity:.86}to{opacity:1}}.breath{animation:breath 4.5s ease-in-out infinite alternate}"
        + "@keyframes say{0%,18%{opacity:1}19.4%,97.6%{opacity:0}99.6%,to{opacity:1}}"
        + f".say{{animation:say {long}s linear infinite}}"
        + f"@keyframes fly{{{frames}}}.dust circle{{animation:fly {long}s linear infinite}}@keyframes shown{{0%{{opacity:0}}{shows}to{{opacity:0}}}}.dust{{opacity:0;animation:shown {long}s linear infinite}}"
    )
    fade = f'<linearGradient id="fx"><stop stop-color="#000"/><stop offset=".12" stop-color="#fff"/><stop offset=".88" stop-color="#fff"/><stop offset="1" stop-color="#000"/></linearGradient><mask id="fade"><rect width="{n(wide)}" height="{high}" fill="url(#fx)"/></mask>'
    write(name, high, "CADE, a software factory for your open issues", body, css, SPECTRUM.replace('"150"', f'"{n(wide * .18)}"').replace('"688"', f'"{n(wide * .82)}"') + GRAIN + fade + f'<image id="light" href="{glow}" width="{n(wide)}" height="{high}" preserveAspectRatio="none"/><mask id="lit"><use href="#light"/><use href="#light"/></mask>', type_, wide=wide)


def logo():
    # The mark is the light of the page as a plain shape: a ring, and one long point to each side.
    ring = (
        '<path d="M-200 0C-138-6-104-20-86-51A100 100 0 0 1 86-51C104-20 138-6 200 0C138 6 104 20 86 51A100 100 0 0 1-86 51C-104 20-138 6-200 0Z'
        'M71 0A71 71 0 1 0-71 0A71 71 0 1 0 71 0Z" fill-rule="evenodd"'
    )
    hole = 71
    hue = f'<linearGradient id="hue" gradientUnits="userSpaceOnUse" x1="-170" x2="170" y1="0" y2="0"><stop stop-color="{RED}"/><stop offset=".5" stop-color="{VIOLET}"/><stop offset="1" stop-color="{BLUE}"/></linearGradient>'
    orbit = n(hole - 20)
    spark = f'<g class="orbit"><circle r="8" cx="{orbit}" fill="{PAPER}"/></g>'
    css = "@keyframes orbit{to{transform:rotate(360deg)}}.orbit{animation:orbit 7s linear infinite}"
    write("mark", 280, "CADE", f'<g transform="translate(210 140)">{ring} fill="url(#hue)"/>{spark}</g>', css, hue, wide=420, plate=False)
    write("mark-white", 280, "CADE", f'<g transform="translate(210 140)">{ring} fill="{PAPER}"/><circle r="8" cx="{orbit}" fill="{PAPER}" transform="rotate(-38)"/></g>', "", "", wide=420, plate=False)
    for suffix, ink in (("", INK), ("-dark", PAPER)):
        type_ = Type()
        body = f'<g transform="translate(70 38) scale(.335)">{ring} fill="url(#hue)"/>{spark.replace(PAPER, ink)}</g>' + type_.text("CADE", 156, 55, 46, 600, ink, spacing=0.02)
        write(f"logo{suffix}", 76, "CADE", body, css, hue, type_, wide=284, plate=False)

    # The foot of the page: the light seen from far away, with the name under it.
    dice, type_, high = seeded(5), Type(), 250
    body = stars(dice, 90, W, high, lambda x, y: (1 - math.exp(-((y - 96) / 40) ** 2)) * smooth(0, 60, x) * smooth(0, 60, W - x) * smooth(0, 30, y) * smooth(0, 30, high - y))
    far = light("far", W, 192, 62, W / 2, 96, 419 / 62 * 1.02, 0.12, 0.8)
    body += f'<g class="breath"><image href="{far}" width="{W}" height="192" preserveAspectRatio="none"/></g>'
    body += f'<g class="run" fill="none" stroke="url(#wide)" stroke-width="1" stroke-linecap="round">{streams(dice, 62, W / 2, 96, 22, 419 / 62)}</g>'
    body += type_.text("CADE", W / 2, 103, 21, 600, anchor="middle", spacing=0.02)
    body += type_.text("A software factory for your backlog, in your own cloud.", W / 2, 216, 18, 400, DUST, anchor="middle")
    css = STAR_CSS + STREAM_CSS + "@keyframes breath{from{opacity:.84}to{opacity:1}}.breath{animation:breath 4.5s ease-in-out infinite alternate}"
    write("footer", high, "CADE, a software factory for your backlog, in your own cloud", body, css, SPECTRUM.replace('"hue"', '"wide"'), type_)


def headline():
    """The one sentence under the buttons. It is a picture because GitHub fixes the size of a heading and draws a line under it."""
    for name, wide, size, lines in (("headline", W, 31, ["CADE is a software factory that runs in your own cloud."]), ("headline-phone", 360, 29, ["CADE is a software", "factory that runs in", "your own cloud."])):
        for suffix, ink in (("", INK), ("-dark", PAPER)):
            type_ = Type()
            high = round(len(lines) * size * 1.28 + 14)
            body = "".join(type_.text(line, wide / 2, 7 + size * (1 + i * 1.28), size, 600, ink, anchor="middle", spacing=-0.02) for i, line in enumerate(lines))
            write(f"{name}{suffix}", high, lines[0] if len(lines) == 1 else " ".join(lines), body, "", "", type_, wide=wide, plate=False)


def buttons():
    arrow = "M0 6h14M9.5 1.5 14 6l-4.5 4.5"
    for name, words, main in (("site", "Visit cade.team", True), ("how", "How it works", False), ("setup", "Setup guide", False), ("docs", "Documentation", False)):
        for suffix, solid, on_solid, back, edge, ink in (("", INK, PAPER, "#ffffff", "#c9c6bb", INK), ("-dark", PAPER, INK, "#151a21", "#3a414c", PAPER)):
            type_ = Type()
            long = type_.width(words, 15, 500)
            wide = round(long + 48 + (26 if main else 0))
            fill, line, colour = (solid, solid, on_solid) if main else (back, edge, ink)
            body = f'<rect x="4.5" y="4.5" width="{wide - 1}" height="43" rx="21.5" fill="{fill}" stroke="{line}"/>' + type_.text(words, 28, 31.4, 15, 500, colour)
            if main:
                body += f'<g transform="translate({n(long + 40)} 20)"><path class="go" d="{arrow}" fill="none" stroke="{colour}" stroke-width="1.6"/></g>'
            css = "@keyframes go{0%,70%,to{transform:none}82%{transform:translateX(4px)}}.go{animation:go 4s ease-in-out infinite}" if main else ""
            write(f"button-{name}{suffix}", 52, words, body, css, "", type_, wide=wide + 8, plate=False)


if __name__ == "__main__":
    hero()
    hero("hero-phone", 360, 372, 122, 188, 36, 21, (170, 202, 227), False, 240, 70, 26, 0.34, 1.0, 74)
    logo()
    headline()
    buttons()
