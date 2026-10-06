"""Record the narrated, subtitled walkthrough of AI Wealth Simulator.

    ..\\AIWealthSimulator-env\\venv\\Scripts\\python.exe tools\\record_demo_video.py
    ...record_demo_video.py --only stocks,suggestions     re-record some scenes, then re-join
    ...record_demo_video.py --rehearse                    run every beat quickly, screenshots only
    ...record_demo_video.py --join-only                   re-join the scenes already recorded

Produces docs/demo/aiwealth-demo.mp4 (all scenes, with a title card before each) and its captions as .srt and .vtt.
The per-scene clips and working files stay in ..\\AIWealthSimulator-env\\video-work, off the repository.

It needs: dist\\server built (build-exe.ps1), SQL Server Express with the database, ffmpeg (..\\netsentry-env\\ffmpeg),
and a Python with playwright and edge-tts (the venv in ..\\AIWealthSimulator-env). The browser is the installed
Microsoft Edge. The local AI is not started, so the assistant answers in mock mode, quickly and from the same tools.

THE VOICE
Microsoft's neural voice en-IN-NeerjaExpressiveNeural (the voice behind Edge's "Read aloud"), at +50% speed, which
is exactly 1.5 times its normal pace. It is synthesised speech, and the README says so. The narration text is sent to
Microsoft's speech service to be spoken; it describes only the synthetic demo data.

HOW SYNC IS KEPT (as in the NetSentry recorder this is based on)
Every line is spoken first and measured. The browser then performs the beat's action and holds for exactly as long as
the line takes. Each beat's start is read off the real clock, and the audio is placed at that moment, so clicks and
page loads never push the picture behind the voice. The sign-in before the first beat is cut from the clip.

CAPTIONS
Burnt in with no box behind them (outline and shadow only), so the interface stays visible. Also written as .srt/.vtt.

THE DATA
The database is rebuilt from SQL Scripts 02 to 04 before recording, so every figure is the seeded one, and the
recording's own trade (five shares for Rohan) doesn't pile up across runs.
"""

from __future__ import annotations

import argparse
import asyncio
import json
import math
import os
import pathlib
import re
import shutil
import subprocess
import sys
import time
import urllib.request
import wave

ROOT = pathlib.Path(__file__).resolve().parent.parent
ENV = ROOT.parent / "AIWealthSimulator-env"
sys.path.insert(0, str(ROOT / "tools"))

from playwright.async_api import async_playwright                 # noqa: E402
from demo_script import SCENES                                    # noqa: E402

OUT = ROOT / "docs" / "demo"
WORK = ENV / "video-work"
PORT = 5097
BASE = f"http://127.0.0.1:{PORT}"
SIZE = {"width": 1920, "height": 1080}
DSF = 2

VOICE = "en-IN-NeerjaExpressiveNeural"
RATE = "+50%"                    # 1.5x the voice's normal speed
MIN_HOLD = 1.2                   # a beat never holds for less, so an action still reads
TAIL = 0.3                       # breath between lines (short: the pace is meant to be brisk)
LEAD_IN = 0.4
SUBTITLE_SIZE = 9                # libass size against 288 lines: about 29px at 1080p
WRAP = 84
CUE_CHARS = 2 * WRAP

SQLCMD = r"C:\Program Files\Microsoft SQL Server\Client SDK\ODBC\180\Tools\Binn\SQLCMD.EXE"
SERVER_EXE = ROOT / "dist" / "server" / "AIWealthSimulator.exe"


def find_ffmpeg() -> str:
    for candidate in (shutil.which("ffmpeg"), ROOT.parent / "netsentry-env" / "ffmpeg" / "bin" / "ffmpeg.exe"):
        if candidate and pathlib.Path(candidate).exists():
            return str(candidate)
    raise SystemExit("ffmpeg was not found (looked on PATH and in ..\\netsentry-env\\ffmpeg\\bin).")


FFMPEG = find_ffmpeg()


def run(args: list[str], **kw) -> subprocess.CompletedProcess:
    proc = subprocess.run(args, capture_output=True, text=True, **kw)
    if proc.returncode != 0:
        raise RuntimeError(f"{pathlib.Path(args[0]).name} failed:\n{(proc.stderr or proc.stdout or '')[-1500:]}")
    return proc


# ---------------------------------------------------------------- data and server
def reset_database() -> None:
    """Rebuild the tables and seed from the scripts (-I: the filtered unique index needs QUOTED_IDENTIFIER ON)."""
    for script in ("02_CreateTables.sql", "03_SeedDemoData.sql", "04_StoredProcedures.sql"):
        run([SQLCMD, "-S", r".\SQLEXPRESS", "-E", "-C", "-I", "-b", "-d", "AIWealthSimulatorDB", "-i", str(ROOT / "SQL Scripts" / script)])


def start_server() -> subprocess.Popen:
    if not SERVER_EXE.exists():
        raise SystemExit(f"{SERVER_EXE} not found: run build-exe.ps1 first.")
    env = dict(os.environ, ASPNETCORE_URLS=BASE, ASPNETCORE_ENVIRONMENT="Production", Hosting__LocalOnly="true")
    log = open(WORK / "server.log", "w", encoding="utf-8")
    proc = subprocess.Popen([str(SERVER_EXE)], cwd=str(SERVER_EXE.parent), env=env, stdout=log, stderr=subprocess.STDOUT)
    for _ in range(120):
        try:
            with urllib.request.urlopen(BASE + "/health/details", timeout=5) as r:
                details = json.loads(r.read())
                if details.get("dataMode") != "sql":
                    proc.kill()
                    raise SystemExit("The server is on demo data, not SQL Server: the video would show the demo banner.")
                return proc
        except (OSError, ValueError):
            time.sleep(0.5)
    proc.kill()
    raise SystemExit("The server did not start; see video-work\\server.log.")


# ---------------------------------------------------------------- narration
def speak(text: str, path: pathlib.Path) -> float:
    """One line to a WAV with the neural voice. Returns its length in seconds."""
    mp3 = path.with_suffix(".mp3")
    run([sys.executable, "-m", "edge_tts", "--voice", VOICE, f"--rate={RATE}", "--text", text, "--write-media", str(mp3)])
    run([FFMPEG, "-y", "-loglevel", "error", "-i", str(mp3), "-ar", "24000", "-ac", "1", str(path)])
    with wave.open(str(path)) as w:
        return w.getnframes() / float(w.getframerate())


# ---------------------------------------------------------------- captions
def split_cues(start: float, dur: float, text: str) -> list[tuple[float, float, str]]:
    """One spoken line as one or more two-line captions, timed by length."""
    sentences = re.split(r"(?<=[.!?])\s+", text.strip())
    chunks, cur = [], ""
    for s in sentences:
        if cur and len(cur) + 1 + len(s) > CUE_CHARS:
            chunks.append(cur)
            cur = s
        else:
            cur = (cur + " " + s).strip()
    if cur:
        chunks.append(cur)
    pieces = []
    for c in chunks:
        while len(c) > CUE_CHARS:
            cut = c.rfind(", ", 0, CUE_CHARS)
            if cut < CUE_CHARS * 0.4:
                cut = c.rfind(" ", 0, CUE_CHARS)
            pieces.append(c[:cut + 1].strip())
            c = c[cut + 1:].strip()
        pieces.append(c)
    total = sum(len(p) for p in pieces) or 1
    out, t = [], start
    for p in pieces:
        d = dur * len(p) / total
        out.append((t, t + d, p))
        t += d
    return out


def _wrap(text: str) -> list[str]:
    rows, row = [], ""
    for w in text.split():
        if row and len(row) + len(w) + 1 > WRAP:
            rows.append(row)
            row = w
        else:
            row = (row + " " + w).strip()
    if row:
        rows.append(row)
    return rows


def ts(t: float, sep: str = ".") -> str:
    h, rem = divmod(max(0.0, t), 3600)
    m, s = divmod(rem, 60)
    return f"{int(h):02d}:{int(m):02d}:{s:06.3f}".replace(".", sep)


def write_captions(stem: pathlib.Path, cues) -> None:
    srt, vtt = [], ["WEBVTT", ""]
    for i, (a, b, text) in enumerate(cues, 1):
        body = "\n".join(_wrap(text))
        srt += [str(i), f"{ts(a, ',')} --> {ts(b, ',')}", body, ""]
        vtt += [str(i), f"{ts(a)} --> {ts(b)}", body, ""]
    stem.with_suffix(".srt").write_text("\n".join(srt), encoding="utf-8")
    stem.with_suffix(".vtt").write_text("\n".join(vtt), encoding="utf-8")


def read_srt(path: pathlib.Path):
    out = []
    for block in path.read_text(encoding="utf-8").strip().split("\n\n"):
        rows = block.strip().split("\n")
        if len(rows) < 3:
            continue
        a, _, b = rows[1].partition(" --> ")
        secs = lambda t: (lambda h, m, s: int(h) * 3600 + int(m) * 60 + float(s))(*t.replace(",", ".").split(":"))  # noqa: E731
        out.append((secs(a), secs(b), " ".join(rows[2:])))
    return out


# ---------------------------------------------------------------- the pointer
CURSOR_SCRIPT = r"""
(() => {
  const SVG = '<svg xmlns="http://www.w3.org/2000/svg" width="26" height="26" viewBox="0 0 26 26"><path d="M3 2 L3 21 L8.2 16.1 '
    + 'L11.8 24 L15 22.6 L11.5 14.8 L18.4 14.8 Z" fill="#ffffff" stroke="#0a0e14" stroke-width="1.5" stroke-linejoin="round"/></svg>';
  let x = 960, y = 540, el = null;
  const place = () => { el.style.transform = `translate(${x - 3}px, ${y - 2}px)`; };
  const ensure = () => {
    if (el && el.isConnected) return el;
    el = document.createElement("div");
    el.setAttribute("aria-hidden", "true");
    el.innerHTML = SVG;
    el.style.cssText = "position:fixed;left:0;top:0;width:26px;height:26px;pointer-events:none;z-index:2147483647;"
      + "filter:drop-shadow(0 1px 2px rgba(0,0,0,.6));";
    place();
    (document.body || document.documentElement).appendChild(el);
    return el;
  };
  const ring = () => {
    const r = document.createElement("div");
    r.setAttribute("aria-hidden", "true");
    r.style.cssText = `position:fixed;left:${x - 17}px;top:${y - 17}px;width:34px;height:34px;border-radius:50%;pointer-events:none;`
      + "border:2px solid rgba(15,118,110,.95);background:rgba(15,118,110,.18);z-index:2147483646;transform:scale(.35);opacity:1;"
      + "transition:transform .5s ease-out,opacity .5s ease-out;";
    document.body.appendChild(r);
    requestAnimationFrame(() => requestAnimationFrame(() => { r.style.transform = "scale(1.35)"; r.style.opacity = "0"; }));
    setTimeout(() => r.remove(), 650);
  };
  addEventListener("pointermove", e => { x = e.clientX; y = e.clientY; ensure(); place(); }, true);
  addEventListener("pointerdown", () => { ensure(); ring(); }, true);
  document.addEventListener("DOMContentLoaded", ensure);
})();
"""


class Pointer:
    """The mouse, moved the way a person moves it: eased, never teleported."""

    def __init__(self, page):
        self.page = page
        self.x, self.y = SIZE["width"] / 2, SIZE["height"] / 2

    async def glide(self, x: float, y: float) -> None:
        dist = math.hypot(x - self.x, y - self.y)
        if dist < 2:
            return
        ms = min(800.0, 250.0 + dist * 0.4)
        n = max(8, int(ms / 24))
        x0, y0 = self.x, self.y
        for i in range(1, n + 1):
            t = i / n
            e = t * t * (3 - 2 * t)
            await self.page.mouse.move(x0 + (x - x0) * e, y0 + (y - y0) * e)
            await self.page.wait_for_timeout(12)
        self.x, self.y = x, y

    async def to(self, selector: str, where=(0.5, 0.5)):
        last = None
        for _ in range(6):
            el = self.page.locator(selector).first
            try:
                if not await el.count():
                    raise LookupError(f"nothing matches {selector}")
                await el.scroll_into_view_if_needed(timeout=2000)
                box = await el.bounding_box()
                if not box:
                    raise LookupError(f"{selector} is not visible")
                await self.glide(box["x"] + box["width"] * where[0], box["y"] + box["height"] * where[1])
                return el
            except Exception as exc:                                  # noqa: BLE001
                last = exc
                await self.page.wait_for_timeout(400)
        raise last

    async def click(self, selector: str) -> None:
        await self.to(selector)
        await self.page.wait_for_timeout(150)
        await self.page.mouse.down()
        await self.page.wait_for_timeout(70)
        await self.page.mouse.up()


async def settle(page) -> None:
    try:
        await page.wait_for_load_state("networkidle", timeout=8000)
    except Exception:                                                  # noqa: BLE001
        pass
    await page.wait_for_timeout(500)        # charts animate in


async def do_action(page, ptr: Pointer, action, arg) -> None:
    if action == "wait":
        return
    if action == "goto":
        await page.goto(BASE + arg, wait_until="domcontentloaded")
        await settle(page)
    elif action == "hover":
        await ptr.to(arg)
    elif action == "move":
        await ptr.glide(*arg)
    elif action == "click":
        await ptr.click(arg)
        await settle(page)
    elif action == "scroll":
        steps = max(6, abs(int(arg)) // 45)
        for _ in range(steps):
            await page.mouse.wheel(0, arg / steps)
            await page.wait_for_timeout(26)
    elif action == "type":
        sel, text = arg
        await ptr.click(sel)
        box = page.locator(sel).first
        await box.fill("")
        await box.type(text, delay=70)
    elif action == "select":
        # A filter that applies on change: choose the option, then wait for the page it loads.
        sel, value = arg
        await ptr.to(sel)
        await page.wait_for_timeout(250)
        await page.select_option(sel, value)
        await settle(page)
    elif action == "press":
        await page.keyboard.press(arg)
        await page.wait_for_timeout(450)
    elif action == "keys":
        await page.keyboard.type(arg, delay=110)
        await page.wait_for_timeout(600)
    elif action == "ask":
        # Opens the Ask AI drawer if it's closed, types the question, sends, and waits for the answer.
        if not await page.locator("#copilotInput").is_visible():
            await ptr.click(".topbar [data-ask-ai]")
            await page.wait_for_timeout(700)
        await ptr.click("#copilotInput")
        await page.locator("#copilotInput").fill("")
        await page.locator("#copilotInput").type(arg, delay=28)
        before = await page.locator("#copilotLog .msg").count()
        await ptr.click("[data-copilot-form] button[type='submit']")
        for _ in range(60):
            await page.wait_for_timeout(250)
            msgs = page.locator("#copilotLog .msg")
            if await msgs.count() >= before + 2 and await msgs.last.locator(".ai-limit").count() > 0:
                break
        await page.locator("#copilotLog .msg").last.scroll_into_view_if_needed()
    else:
        raise ValueError(f"unknown action {action!r}")


async def sign_in(page, who) -> None:
    email, password, login_page = who
    await page.goto(f"{BASE}/Account/{login_page}", wait_until="domcontentloaded")
    await page.fill("#Email", email)
    await page.fill("#Password", password)
    async with page.expect_navigation():
        await page.click("form[action*='Login'] button[type='submit']")


async def record_scene(pw, scene, audio, rehearse=False):
    d = WORK / scene["id"]
    if d.exists():
        shutil.rmtree(d)
    d.mkdir(parents=True)
    browser = await pw.chromium.launch(channel="msedge")
    ctx = await browser.new_context(viewport=SIZE, device_scale_factor=DSF, record_video_dir=str(d),
                                    record_video_size=SIZE, color_scheme="light")
    await ctx.add_init_script(CURSOR_SCRIPT)
    page = await ctx.new_page()
    t0 = time.monotonic()
    now = lambda: time.monotonic() - t0        # noqa: E731
    errors: list[str] = []
    page.on("pageerror", lambda e: errors.append(str(e)))
    if scene["as"]:
        await sign_in(page, scene["as"])
    await page.goto(BASE + scene["start"], wait_until="domcontentloaded")
    await settle(page)
    ptr = Pointer(page)
    await page.mouse.move(ptr.x, ptr.y)
    await page.wait_for_timeout(1200)

    lead = max(0.0, now() - LEAD_IN)
    cues, lines = [], []
    for i, (text, action, arg) in enumerate(scene["beats"]):
        wav, dur = audio.get(f"{scene['id']}-{i:02d}", (None, 0.0))
        try:
            await do_action(page, ptr, action, arg)
        except Exception as exc:                                      # noqa: BLE001
            errors.append(f"beat {i} {action} {arg!r}: {str(exc)[:160]}")
        start = now()
        if text.strip():
            cues += split_cues(start - lead, dur, text)
            if wav:
                lines.append((start - lead, str(wav)))
        hold = MIN_HOLD if rehearse or not text.strip() else max(MIN_HOLD, dur + TAIL)
        if not text.strip():
            hold = 0.7
        await page.wait_for_timeout(int(hold * 1000))
        if rehearse:
            await page.screenshot(path=str(d / f"beat-{i:02d}.png"))
    length = now() - lead
    video = page.video
    await ctx.close()
    await browser.close()
    raw = pathlib.Path(await video.path()) if video else None
    (d / "timing.json").write_text(json.dumps({"lead": lead, "length": length, "lines": lines}), encoding="utf-8")
    return raw, cues, length, lead, errors


def scene_audio(scene_id: str, lines, length: float) -> pathlib.Path:
    """The scene's lines, each placed at the moment it was spoken over, as one WAV."""
    seq, clock = [], 0.0

    def silence(seconds):
        sil = WORK / f"sil-{scene_id}-{len(seq)}.wav"
        run([FFMPEG, "-y", "-loglevel", "error", "-f", "lavfi", "-i", "anullsrc=r=24000:cl=mono", "-t", f"{seconds:.3f}", str(sil)])
        seq.append(sil)

    for start, wav in lines:
        if start - clock > 0.01:
            silence(start - clock)
            clock = start
        seq.append(pathlib.Path(wav))
        with wave.open(str(wav)) as w:
            clock += w.getnframes() / float(w.getframerate())
    if length - clock > 0.01:
        silence(length - clock)
    listing = WORK / f"{scene_id}-audio.txt"
    listing.write_text("\n".join(f"file '{str(p).replace(chr(92), '/')}'" for p in seq), encoding="utf-8")
    out = WORK / f"{scene_id}.wav"
    run([FFMPEG, "-y", "-loglevel", "error", "-f", "concat", "-safe", "0", "-i", str(listing), "-ar", "24000", "-ac", "1", str(out)])
    return out


def subtitle_filter(srt: pathlib.Path) -> str:
    # BorderStyle=1 is outline and shadow only: no box behind the text.
    style = (f"FontName=Segoe UI Semibold,FontSize={SUBTITLE_SIZE},PrimaryColour=&H00FFFFFF,OutlineColour=&H00202020,"
             "BackColour=&H80000000,BorderStyle=1,Outline=1.5,Shadow=0.8,MarginV=24,Alignment=2")
    path = str(srt).replace("\\", "/").replace(":", "\\:")
    return f"subtitles='{path}':force_style='{style}'"


def encode(video, audio, srt, out, lead, length) -> None:
    run([FFMPEG, "-y", "-loglevel", "error", "-ss", f"{lead:.3f}", "-i", str(video), "-i", str(audio),
         "-vf", subtitle_filter(srt), "-t", f"{length:.3f}", "-r", "25",
         "-c:v", "libx264", "-preset", "slow", "-crf", "22", "-pix_fmt", "yuv420p",
         "-c:a", "aac", "-b:a", "128k", "-ar", "44100", "-movflags", "+faststart", str(out)])


CARD_SECONDS = 1.8


def _font() -> str:
    for candidate in ("C:/Windows/Fonts/seguisb.ttf", "C:/Windows/Fonts/segoeui.ttf", "C:/Windows/Fonts/arial.ttf"):
        if pathlib.Path(candidate).exists():
            return candidate.replace(":", "\\:")
    raise SystemExit("no usable font for the title cards")


def title_card(text: str, number: int, path: pathlib.Path) -> None:
    esc = lambda s: s.replace("'", "").replace(":", "\\:").replace(",", "\\,")  # noqa: E731
    font = _font()
    vf = (f"drawtext=fontfile='{font}':text='{esc(text)}':fontcolor=0x0f3d3a:fontsize=64:x=(w-text_w)/2:y=(h-text_h)/2-30,"
          f"drawtext=fontfile='{font}':text='AI Wealth Simulator  ·  {number:02d}':fontcolor=0x5f6b68:fontsize=28:x=(w-text_w)/2:y=(h-text_h)/2+50")
    run([FFMPEG, "-y", "-loglevel", "error", "-f", "lavfi", "-i", f"color=c=0xf3f4f1:s=1920x1080:d={CARD_SECONDS}",
         "-f", "lavfi", "-i", "anullsrc=r=44100:cl=mono", "-vf", vf, "-t", f"{CARD_SECONDS}",
         "-c:v", "libx264", "-preset", "slow", "-crf", "22", "-pix_fmt", "yuv420p", "-c:a", "aac", "-b:a", "128k", "-r", "25", str(path)])


def join(made) -> None:
    listing, cues, clock = [], [], 0.0
    for n, m in enumerate(made):
        card = WORK / f"card-{m['id']}.mp4"
        title_card(m["title"], n, card)
        listing.append(card)
        clock += CARD_SECONDS
        for a, b, text in read_srt(WORK / f"{m['id']}.srt"):
            cues.append((clock + a, clock + b, text))
        listing.append(WORK / f"{m['id']}.mp4")
        clock += m["seconds"]
    concat = WORK / "concat.txt"
    concat.write_text("\n".join(f"file '{str(p).replace(chr(92), '/')}'" for p in listing), encoding="utf-8")
    OUT.mkdir(parents=True, exist_ok=True)
    final = OUT / "aiwealth-demo.mp4"
    run([FFMPEG, "-y", "-loglevel", "error", "-f", "concat", "-safe", "0", "-i", str(concat), "-c", "copy", "-movflags", "+faststart", str(final)])
    write_captions(OUT / "aiwealth-demo", cues)
    print(f"\n  {final.relative_to(ROOT)}  {clock / 60:.1f} min, {final.stat().st_size / 1_048_576:.1f} MB, {len(cues)} captions")


async def main_async(args) -> int:
    WORK.mkdir(parents=True, exist_ok=True)
    wanted = [w.strip().lower() for w in args.only.split(",")] if args.only else None
    scenes = [s for s in SCENES if not wanted or any(w in s["id"] or w in s["title"].lower() for w in wanted)]

    audio = {}
    if not args.rehearse:
        print("  speaking the narration...")
        words = 0
        for scene in scenes:
            for i, (text, _, _) in enumerate(scene["beats"]):
                if text.strip():
                    key = f"{scene['id']}-{i:02d}"
                    audio[key] = (WORK / f"{key}.wav", speak(text, WORK / f"{key}.wav"))
                    words += len(text.split())
        print(f"  {len(audio)} lines, {words} words, {sum(d for _, d in audio.values()) / 60:.1f} min of speech ({VOICE}, {RATE})\n")

    print("  resetting the database to the seed...")
    reset_database()
    server = start_server()
    failed = 0
    try:
        async with async_playwright() as pw:
            for scene in scenes:
                raw, cues, length, lead, errors = await record_scene(pw, scene, audio, args.rehearse)
                failed += bool(errors)
                if not args.rehearse and raw:
                    write_captions(WORK / scene["id"], cues)
                    timing = json.loads((WORK / scene["id"] / "timing.json").read_text(encoding="utf-8"))
                    wav = scene_audio(scene["id"], timing["lines"], length)
                    encode(raw, wav, WORK / f"{scene['id']}.srt", WORK / f"{scene['id']}.mp4", lead, length)
                    index = WORK / "index.json"
                    made = json.loads(index.read_text(encoding="utf-8")) if index.exists() else {}
                    made[scene["id"]] = {"id": scene["id"], "title": scene["title"], "seconds": round(length, 2)}
                    index.write_text(json.dumps(made, indent=2), encoding="utf-8")
                print(f"  [{'ok ' if not errors else 'ERR'}] {scene['id']:<16} {scene['title']:<36} {length:5.1f}s")
                for e in errors[:5]:
                    print(f"        {e}")
    finally:
        server.kill()
    if args.rehearse:
        print(f"\n  rehearsal screenshots in {WORK}\\<scene>\\beat-NN.png")
        return 1 if failed else 0
    join(ordered_index())
    return 1 if failed else 0


def ordered_index():
    made = json.loads((WORK / "index.json").read_text(encoding="utf-8"))
    return [made[s["id"]] for s in SCENES if s["id"] in made and (WORK / f"{s['id']}.mp4").exists()]


def main() -> int:
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    ap.add_argument("--only", default="")
    ap.add_argument("--rehearse", action="store_true")
    ap.add_argument("--join-only", action="store_true")
    args = ap.parse_args()
    if args.join_only:
        join(ordered_index())
        return 0
    return asyncio.run(main_async(args))


if __name__ == "__main__":
    raise SystemExit(main())
