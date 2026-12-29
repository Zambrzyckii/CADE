"""Shared parts of the README graphics: colours, text drawn as outlines, and the frame every file uses."""
import math
import pathlib
import random

import cairo
import gi

gi.require_version("Pango", "1.0")
gi.require_version("PangoCairo", "1.0")
from gi.repository import Pango, PangoCairo  # noqa: E402

HERE = pathlib.Path(__file__).parent
OUT = HERE.parent / "readme"
W = 838

INK, COAL, ASH, RULE = "#070604", "#0e0d0a", "#181713", "#2c2a24"
PAPER, DUST, FAINT = "#f7f5ee", "#aaa699", "#8b887c"
RED, VIOLET, BLUE = "#ff5c78", "#a67dff", "#5c95ff"
GREEN, AMBER, BAD = "#3fb950", "#f2c14e", "#ff5d52"
WRITER, CHECKS, REVIEWER = "#6aa9ff", "#d8d3c4", "#b594ff"
PLANNER, SWEEP, TRIAGE = "#ff9f5a", "#56d4e8", "#ff8fab"

SANS, MONO = "Adwaita Sans", "JetBrainsMono Nerd Font"

# The mark is the light of the page as a plain shape: a ring, and one long point to each side. A small dot circles inside.
RING = (
    '<path d="M-200 0C-138-6-104-20-86-51A100 100 0 0 1 86-51C104-20 138-6 200 0C138 6 104 20 86 51A100 100 0 0 1-86 51C-104 20-138 6-200 0Z'
    'M71 0A71 71 0 1 0-71 0A71 71 0 1 0 71 0Z" fill-rule="evenodd"'
)
RING_HUE = f'<linearGradient id="hue" gradientUnits="userSpaceOnUse" x1="-170" x2="170" y1="0" y2="0"><stop stop-color="{RED}"/><stop offset=".5" stop-color="{VIOLET}"/><stop offset="1" stop-color="{BLUE}"/></linearGradient>'
ORBIT, ORBIT_CSS = 51, "@keyframes orbit{to{transform:rotate(360deg)}}.orbit{animation:orbit 7s linear infinite}"


def n(value, digits=1):
    text = f"{value:.{digits}f}".rstrip("0").rstrip(".") if digits else str(round(value))
    return "0" if text in ("-0", "") else text.replace("-0.", "-.").removeprefix("0") if text.startswith("0.") else text.replace("-0.", "-.")


class Type:
    """Turns text into outlines. A visitor has none of our fonts, and a README picture may load none."""

    def __init__(self):
        self.defs, self.names = [], {}
        self.surface = cairo.RecordingSurface(cairo.CONTENT_ALPHA, None)

    def _layout(self, text, size, weight, family, spacing=0):
        ctx = cairo.Context(self.surface)
        layout = PangoCairo.create_layout(ctx)
        PangoCairo.context_set_resolution(layout.get_context(), 72)
        options = cairo.FontOptions()
        options.set_hint_style(cairo.HINT_STYLE_NONE)
        options.set_hint_metrics(cairo.HINT_METRICS_OFF)
        PangoCairo.context_set_font_options(layout.get_context(), options)
        layout.get_context().set_round_glyph_positions(False)
        font = Pango.FontDescription()
        font.set_family(family)
        font.set_weight(weight)
        font.set_absolute_size(size * Pango.SCALE)
        layout.set_font_description(font)
        attributes = Pango.AttrList()
        attributes.insert(Pango.attr_font_features_new("calt=0, liga=0"))
        if spacing:
            attributes.insert(Pango.attr_letter_spacing_new(round(spacing * size * Pango.SCALE)))
        layout.set_attributes(attributes)
        layout.set_text(text, -1)
        return ctx, layout

    def width(self, text, size, weight=400, family=SANS, spacing=0):
        return self._layout(text, size, weight, family, spacing)[1].get_extents()[1].width / Pango.SCALE

    def outline(self, text, size, weight=400, family=SANS, spacing=0, digits=1):
        ctx, layout = self._layout(text, size, weight, family, spacing)
        ctx.move_to(0, -layout.get_baseline() / Pango.SCALE)
        PangoCairo.layout_path(ctx, layout)
        parts = []
        for kind, points in ctx.copy_path():
            if kind == cairo.PATH_CLOSE_PATH:
                parts.append("Z")
            else:
                parts.append("MLC"[kind] + " ".join(n(p, digits) for p in points).replace(" -", "-"))
        path = "".join(parts)
        return path[: path.rfind("Z") + 1]

    def _glyph(self, char, size, weight, family):
        key = (char, size, weight, family)
        if key not in self.names:
            self.names[key] = f"g{len(self.names)}"
            self.defs.append(f'<path id="{self.names[key]}" d="{self.outline(char, size, weight, family, digits=2 if size < 20 else 1)}"/>')
        return self.names[key]

    def text(self, text, x, y, size=14, weight=400, fill=PAPER, family=SANS, anchor="start", spacing=0, extra=""):
        """One line of text. Every letter is drawn once and used again wherever it repeats."""
        _, layout = self._layout(text, size, weight, family, spacing)
        wide = layout.get_extents()[1].width / Pango.SCALE - spacing * size
        x -= {"start": 0, "middle": wide / 2, "end": wide}[anchor]
        out, at = [], 0
        for char in text:
            if char != " ":
                left = layout.index_to_pos(at).x / Pango.SCALE
                out.append(f'<use href="#{self._glyph(char, size, weight, family)}" x="{n(x + left, 2)}" y="{n(y, 2)}"/>')
            at += len(char.encode())
        return f'<g fill="{fill}"{" " + extra if extra else ""}>{"".join(out)}</g>'

    def runs(self, parts, x, y, size=14, weight=400, family=SANS, extra=""):
        """One line made of (text, colour) parts."""
        out = []
        for text, fill in parts:
            out.append(self.text(text, x, y, size, weight, fill, family))
            x += self.width(text, size, weight, family)
        return f'<g{" " + extra if extra else ""}>{"".join(out)}</g>'

    def mono(self, text, x, y, size=12.5, fill=DUST, anchor="start", weight=400, extra="", spacing=0):
        return self.text(text, x, y, size, weight, fill, MONO, anchor, spacing, extra)


def write(name, high, title, body, css="", defs="", type_=None, wide=W, plate=True, radius=14):
    """Writes the picture twice. The plain file brings its own dark plate, for GitHub's light theme and for every other
    place. The file with -dark in its name has no plate, so on GitHub's dark theme it melts into the page."""
    glyphs = "".join(type_.defs) if type_ else ""
    sizes = []
    for suffix, ground in (("", True), ("-dark", False)) if plate else (("", False),):
        back = f'<rect width="{n(wide)}" height="{n(high)}" rx="{radius}" fill="{INK}"/>' if ground else ""
        svg = (
            f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 {n(wide)} {n(high)}" width="{n(wide)}" height="{n(high)}" role="img">'
            f"<title>{title}</title><style>{css}@media (prefers-reduced-motion:reduce){{*{{animation:none!important}}}}</style>"
            f"<defs>{defs}{glyphs}</defs>{back}{body}</svg>\n"
        )
        for name_, light, dark in (("$GROUND", INK, "#0d1117"), ("$PANEL", COAL, "#080a0f"), ("$CARD", ASH, "#12161d"), ("$LINE", RULE, "#262c36")):
            svg = svg.replace(name_, light if ground else dark)
        path = OUT / f"{name}{suffix}.svg"
        path.write_text(svg)
        sizes.append(f"{path.name} {len(svg) // 1024} KB")
    print(", ".join(sizes))


def seeded(seed):
    return random.Random(seed)


def smooth(a, b, value):
    u = max(0, min(1, (value - a) / (b - a)))
    return u * u * (3 - 2 * u)


def stars(dice, count, wide, high, keep=lambda x, y: 1):
    """Plain white dots in three groups, two of which dim and brighten."""
    groups = [[], [], []]
    for i in range(count):
        x, y, big = dice.random() * wide, dice.random() * high, dice.random() ** 4
        shine = min(1, 0.28 + dice.random() * 0.5 + big * 0.22) * keep(x, y)
        if shine > 0.05:
            groups[0 if i % 5 < 3 else i % 5 - 2].append(
                f'<circle cx="{n(x)}" cy="{n(y)}" r="{n((1 + big * 2.2) / 2, 2)}" opacity="{n(shine, 2)}"/>'
            )
    return "".join(f'<g fill="#fff" class="s{i}">{"".join(group)}</g>' for i, group in enumerate(groups))


STAR_CSS = "@keyframes glint{from{opacity:.2}to{opacity:1}}.s1,.s2{animation:glint 5.2s ease-in-out infinite alternate}.s2{animation-duration:7.3s;animation-delay:-3s}"
