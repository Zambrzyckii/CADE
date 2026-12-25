"""The four safety pictures of cade.team, cut to half the width of a README."""
import re

from scenes import *  # noqa: F403

VIEW = (115, 410)


def card(name, high, title, body, css, defs, t, move=-VIEW[0]):
    write(name, high, title, f'<g transform="translate({move} 0)">{body}</g>', css, defs, t, wide=VIEW[1], radius=10)


def sandbox():
    t = Type()
    lines = [(48, 68, 56, 34), (58, 72, 44, 60), (70, 52, 64, 38), (66, 40, 72, 50)]
    runs = [("run 412", WRITER, 0), ("run 409", REVIEWER, 2.2), ("plan 420", PLANNER, 4.5), ("night 7", SWEEP, 6.7)]
    body = ""
    for i, ((name, colour, at), bars) in enumerate(zip(runs, lines)):
        x = 12 + i * 98
        inside = f'<rect x="{x}" y="42" width="92" height="142" rx="12" fill="$PANEL" stroke="#4a473f" stroke-width="1.5"/><circle cx="{x + 14}" cy="62" r="7" fill="{colour}" fill-opacity=".25"/><circle cx="{x + 14}" cy="62" r="4" fill="{colour}"/>' + t.mono(name, x + 24, 66.4, 12)
        for k, long in enumerate(bars):
            inside += f'<rect class="b{k}" style="animation-delay:-{n(at)}s;transform-origin:{x + 14}px 0" x="{x + 14}" y="{88 + k * 18}" width="{min(long, 66)}" height="7" rx="3.5" fill="{colour}" fill-opacity=".55"/>'
        inside += t.mono("4 GiB", x + 14, 173, 12, FAINT)
        body += f'<g class="box" style="animation-delay:-{n(at)}s;transform-origin:{x + 46}px 113px">{inside}</g>'
    css = "@keyframes box{0%{opacity:0;transform:scale(.9)}9%,80%{opacity:1;transform:none}92%,to{opacity:0;transform:scale(1.05)}}.box{animation:box 9s cubic-bezier(.2,.7,.2,1) infinite}"
    for k in range(4):
        css += f"@keyframes b{k}{{0%,{12 + 14 * k}%{{transform:scaleX(0)}}{24 + 14 * k}%,to{{transform:none}}}}.b{k}{{animation:b{k} 9s linear infinite}}"
    card("safety-sandbox", 230, "Every run gets a container of its own and the container goes away after it", body, css, "", t, 0)


def door():
    t = Type()
    body = f'<path d="M318 101V52a14 14 0 0 0-14-14H142a14 14 0 0 0-14 14v126a14 14 0 0 0 14 14h162a14 14 0 0 0 14-14v-49" fill="$PANEL" stroke="#4a473f" stroke-width="1.5" stroke-linecap="round"/>' + t.mono("network of a run", 146, 178, 12.5)
    body += f'<g fill="none" stroke-linecap="round"><path class="h1" d="M206 38h34" stroke="{BAD}" stroke-width="3.5"/><path class="h2" d="M128 124v34" stroke="{BAD}" stroke-width="3.5"/><g class="way" stroke-width="1.6" stroke-dasharray="2 6"><path d="M318 115h54" stroke="{VIOLET}"/><path d="M409 99V74" stroke="{BLUE}"/><path d="M409 131v25" stroke="{RED}"/></g></g>'
    body += f'<rect x="372" y="99" width="74" height="32" rx="9" fill="{PAPER}"/>' + t.mono("proxy", 409, 119.4, 13, INK, "middle", 700)
    body += t.mono("Claude API", 409, 63, 13, PAPER, "middle") + t.mono("package", 409, 175, 13, PAPER, "middle") + t.mono("registries", 409, 192, 13, PAPER, "middle")
    body += f'<circle class="t1" cx="223" cy="108" r="5" fill="{BAD}"/><circle class="t2" cx="223" cy="108" r="5" fill="{BAD}"/><g class="pass"><circle r="10" fill="{VIOLET}" fill-opacity=".3"/><circle r="5" fill="{VIOLET}"/></g><g class="pass2"><circle r="10" fill="{BLUE}" fill-opacity=".3"/><circle r="5" fill="{BLUE}"/></g>'
    css = (
        "@keyframes d{to{stroke-dashoffset:-16}}.way path{animation:d 1.2s linear infinite}.h1,.h2,.t1,.t2,.pass,.pass2{animation:6s linear infinite;opacity:0}"
        "@keyframes t1{0%{opacity:0;transform:none}4%{opacity:1;transform:none}18%{opacity:1;transform:translateY(-63px)}32%,to{opacity:0;transform:none}}.t1{animation-name:t1}"
        "@keyframes h1{0%,17%{opacity:0}18%{opacity:1}34%,to{opacity:0}}.h1{animation-name:h1}"
        "@keyframes t2{0%,34%{opacity:0;transform:none}37%{opacity:1;transform:none}52%{opacity:1;transform:translate(-88px,33px)}64%,to{opacity:0;transform:none}}.t2{animation-name:t2}"
        "@keyframes h2{0%,51%{opacity:0}52%{opacity:1}66%,to{opacity:0}}.h2{animation-name:h2}"
        "@keyframes pass{0%,66%{opacity:0;transform:translate(223px,115px)}69%{opacity:1}84%{opacity:1;transform:translate(366px,115px)}85%,to{opacity:0;transform:translate(366px,115px)}}.pass{animation-name:pass}"
        "@keyframes pass2{0%,86%{opacity:0;transform:translate(409px,96px)}87%{opacity:1}94%{opacity:1;transform:translate(409px,74px)}98%,to{opacity:0;transform:translate(409px,70px)}}.pass2{animation-name:pass2}"
    )
    card("safety-door", 230, "The only way out of the network of a run is a proxy with an allowlist", body, css, "", t, -92)


def scan():
    t, body = Type(), ""
    for y, short, long in ((41, 12, 150), (67, 12, 214), (93, 12, 118), (145, 12, 186), (171, 12, 64)):
        body += f'<rect x="178" y="{y + 1}" width="{short}" height="6" rx="3" fill="$LINE"/><rect x="204" y="{y}" width="{long}" height="8" rx="4" fill="$LINE"/>'
    secret = '+ token = "••••••••••••••••"'
    body += t.mono(secret, 178, 128, 13, DUST) + f'<g class="found"><rect x="166" y="110" width="308" height="26" rx="7" fill="{BAD}" fill-opacity=".1" stroke="{BAD}" stroke-opacity=".6" stroke-width="1.2"/>{t.mono(secret, 178, 128, 13, BAD)}</g>'
    body += f'<g class="beam"><rect x="166" y="0" width="308" height="44" fill="url(#beam)"/><rect x="166" y="44" width="308" height="2" rx="1" fill="{BLUE}"/></g>'
    body += f'<g class="stopped"><rect x="284" y="183" width="190" height="27" rx="13.5" fill="{BAD}" fill-opacity=".12" stroke="{BAD}" stroke-opacity=".6"/>{t.mono("stopped, nothing pushed", 379, 200.8, 12.5, BAD, "middle")}</g>'
    css = (
        ".beam,.found,.stopped{animation:5s linear infinite}@keyframes beam{0%{transform:translateY(-10px);opacity:0}6%{opacity:1}46%{transform:translateY(91px);opacity:1}56%,to{transform:translateY(91px);opacity:0}}.beam{animation-name:beam;opacity:0}"
        "@keyframes found{0%,46%{opacity:0}52%,94%{opacity:1}to{opacity:0}}.found{animation-name:found}@keyframes stopped{0%,54%{opacity:0}62%,94%{opacity:1}to{opacity:0}}.stopped{animation-name:stopped}"
    )
    defs = f'<linearGradient id="beam" x2="0" y2="1"><stop stop-color="{BLUE}" stop-opacity="0"/><stop offset="1" stop-color="{BLUE}" stop-opacity=".18"/></linearGradient>'
    card("safety-secrets", 230, "A secret scan stops a run that leaked a token and nothing is pushed", body, css, defs, t)


def merge():
    t = Type()
    page = (pathlib.Path.home() / "CADE-landing/index.html").read_text()
    moves = "".join(re.findall(r"@keyframes mg-[a-z0-9]+ \{.*\}", page)).replace("  ", " ")
    body = f'<path d="M100 162h440" stroke="url(#ends)" stroke-width="2"/>' + t.mono("main", 130, 186, 12.5)
    body += f'<g class="run" fill="none" stroke-width="2.2" stroke-linecap="round"><path class="twig" pathLength="1" stroke-dasharray="1" d="M170 162c26 0 26-72 52-72h152" stroke="{WRITER}"/><path class="pending" d="M374 90c28 0 28 72 56 72" stroke="{DUST}" stroke-dasharray="2 7"/><path class="glow" pathLength="1" stroke-dasharray="1" d="M374 90c28 0 28 72 56 72" stroke="{GREEN}" stroke-width="9"/><path class="joined" pathLength="1" stroke-dasharray="1" d="M374 90c28 0 28 72 56 72" stroke="{GREEN}"/>'
    body += f'<g class="name">{t.mono("agent/project-issue-412", 222, 72, 12.5)}</g>'
    for i, (x, colour) in enumerate(((250, WRITER), (312, WRITER), (374, REVIEWER)), 1):
        body += f'<g class="c{i}" stroke="none" style="transform-origin:{x}px 90px"><circle cx="{x}" cy="90" r="10" fill="{colour}" fill-opacity=".25"/><circle cx="{x}" cy="90" r="6" fill="{colour}"/></g>'
    o = 'style="transform-origin:430px 162px"'
    body += f'<circle class="halo" {o} cx="430" cy="162" r="9" stroke="{AMBER}" stroke-width="1.5"/><circle class="lock" {o} cx="430" cy="162" r="8" fill="{INK}" stroke="{AMBER}"/><g class="locked" {o} stroke="none"><circle cx="430" cy="162" r="12" fill="{GREEN}" fill-opacity=".25"/><circle cx="430" cy="162" r="7.5" fill="{GREEN}"/></g>'
    body += f'<g class="waits">{t.mono("waits for you", 430, 194, 13, AMBER, "middle")}</g><g class="done">{t.mono("merged", 430, 194, 13, GREEN, "middle")}</g></g><circle cx="170" cy="162" r="5.5" fill="{INK}" stroke="{DUST}" stroke-width="2"/>'
    css = moves + ".run,.run>*{animation:10s cubic-bezier(.45,0,.2,1) infinite}.done,.halo{opacity:0}.joined,.glow{stroke-dashoffset:1}"
    for name in ("run", "twig", "name", "c1", "c2", "c3", "pending", "lock", "waits", "halo", "glow", "locked", "done"):
        css += f".{name}{{animation-name:mg-{name}!important}}"
    css += ".joined{animation-name:mg-join!important}"
    defs = '<linearGradient id="ends" gradientUnits="userSpaceOnUse" x1="100" x2="540" y1="0" y2="0"><stop stop-color="#5a564b" stop-opacity="0"/><stop offset=".15" stop-color="#5a564b"/><stop offset=".85" stop-color="#5a564b"/><stop offset="1" stop-color="#5a564b" stop-opacity="0"/></linearGradient>'
    card("safety-merge", 230, "The pull request waits for you before it is merged", body, css, defs, t)


if __name__ == "__main__":
    sandbox()
    door()
    scan()
    merge()
