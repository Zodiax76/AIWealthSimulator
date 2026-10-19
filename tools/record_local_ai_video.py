"""Record the narrated, captioned walkthrough of the fine-tuned local AI (the tutor before and after, and the copilot).

    ..\\AIWealthSimulator-env\\venv\\Scripts\\python.exe tools\\record_local_ai_video.py
    ...record_local_ai_video.py --only before,after      re-record some scenes, then re-join
    ...record_local_ai_video.py --rehearse               run every beat, screenshots only, no narration
    ...record_local_ai_video.py --join-only              re-join the scenes already recorded

Produces docs/demo/local-ai-walkthrough.mp4 (a title card before each scene) and its captions as .srt and .vtt. The
scenes and their beats are in tools/local_ai_script.py. Working files go to ..\\AIWealthSimulator-env\\video-work\\local-ai.

It needs: the app built (dotnet build), AIWealth Advisor running (.\\LocalAI\\start-ai.ps1, port 11535, with
aiwealth-advisor:7b and aiwealth-tutor:3b-ft3), ffmpeg (..\\netsentry-env\\ffmpeg) and the venv in
..\\AIWealthSimulator-env (Playwright with the installed Microsoft Edge).

THE APP
Started by this script on its built-in demo data (Data__Mode=Demo, Development, http://127.0.0.1:5098), so no SQL
Server database is read or written. It runs once per AI configuration, because LocalAi:TutorModel is read at start-up:
"before" sets it to "" (the main model answers the learning assistant), "after" to aiwealth-tutor:3b-ft3. The AI
Laboratory reads the training runs and model exports from ..\\AIWealthSimulator-env\\ai-platform. The app is stopped
at the end; the local AI is left as it was.

THE VOICE
Windows' offline SAPI voice "Microsoft Zira Desktop" (System.Speech), at rate 2. It is synthesised speech. The
recorder for the main demo uses Edge's online neural voice; that service refused connections when this was made.

WAITING FOR THE MODEL
Replies take 10-60 s on this CPU. The recorder keeps the first moments of the "working" placeholder, cuts the rest of
the wait from the picture, and puts a note on screen with the real time the reply took. Narration is never cut.
"""

from __future__ import annotations

import argparse
import asyncio
import json
import os
import pathlib
import shutil
import subprocess
import sys
import time
import urllib.request
import wave

ROOT = pathlib.Path(__file__).resolve().parent.parent
sys.path.insert(0, str(ROOT / "tools"))

import record_demo_video as rdv                                   # noqa: E402
from local_ai_script import SAY, SCENES, SLIDES                   # noqa: E402
from playwright.async_api import async_playwright                 # noqa: E402

ENV = ROOT.parent / "AIWealthSimulator-env" if (ROOT.parent / "AIWealthSimulator-env").exists() else ROOT.parent
OUT = ROOT / "docs" / "demo"
WORK = ENV / "video-work" / "local-ai"
STEM = "local-ai-walkthrough"
PORT = 5098
BASE = f"http://127.0.0.1:{PORT}"
AI_URL = "http://127.0.0.1:11535"
APP_DLL = ROOT / "bin" / "Debug" / "net10.0" / "AIWealthSimulator.dll"
FFMPEG = rdv.FFMPEG

VOICE = "Microsoft Zira Desktop"
RATE = 2
KEEP_WAITING = 1.6               # seconds of the "working" placeholder kept before a cut
NOTE_SECONDS = 3.2               # how long the "reply took N s" note stays on screen
CARD_TITLE = "AIWealth Advisor · local AI"

CONFIGS = {
    "before": {"LocalAi__TutorModel": ""},
    "after": {"LocalAi__TutorModel": "aiwealth-tutor:3b-ft3"},
}

rdv.BASE = BASE                  # the shared helpers (sign_in, goto) use the module's BASE
rdv.WORK = WORK                  # and scene_audio writes its silences and listings there


# ---------------------------------------------------------------- the app
def port_free(port: int) -> bool:
    import socket
    with socket.socket() as s:
        return s.connect_ex(("127.0.0.1", port)) != 0


def start_app(config: str) -> subprocess.Popen:
    if not APP_DLL.exists():
        raise SystemExit(f"{APP_DLL} not found: run dotnet build first.")
    if not port_free(PORT):
        raise SystemExit(f"Port {PORT} is in use: stop whatever is listening there first.")
    env = dict(os.environ, Data__Mode="Demo", ASPNETCORE_ENVIRONMENT="Development", Security__LoginAttemptsPerMinute="1000",
               AiLab__RunFolders__0=str(ENV / "ai-platform" / "runs"), AiLab__ModelFolders__0=str(ENV / "ai-platform" / "models"),
               **CONFIGS[config])
    env.pop("ASPNETCORE_URLS", None)
    log = open(WORK / f"app-{config}.log", "w", encoding="utf-8")
    proc = subprocess.Popen(["dotnet", str(APP_DLL), "--urls", BASE], cwd=str(ROOT), env=env, stdout=log, stderr=subprocess.STDOUT)
    for _ in range(120):
        try:
            with urllib.request.urlopen(BASE + "/health/details", timeout=5) as r:
                details = json.loads(r.read())
            if details.get("dataMode") != "demo":
                stop_app(proc)
                raise SystemExit("The app isn't on demo data; stopping rather than touch a database.")
            return proc
        except (OSError, ValueError):
            time.sleep(0.5)
    stop_app(proc)
    raise SystemExit(f"The app did not start; see {WORK / f'app-{config}.log'}.")


def stop_app(proc: subprocess.Popen) -> None:
    proc.kill()
    proc.wait(timeout=30)


def warm(model: str) -> None:
    """Load a model into the local AI before recording, so the first reply isn't a cold start."""
    # The same context size and keep-alive as the app (appsettings LocalAi), or Ollama reloads the model on the first real request.
    body = json.dumps({"model": model, "prompt": "Hi", "stream": False, "keep_alive": "30m",
                       "options": {"num_predict": 1, "num_ctx": 8192}}).encode()
    req = urllib.request.Request(AI_URL + "/api/generate", data=body, headers={"Content-Type": "application/json"})
    with urllib.request.urlopen(req, timeout=600) as r:
        r.read()


# ---------------------------------------------------------------- narration
def spoken(text: str) -> str:
    for written in sorted(SAY, key=len, reverse=True):
        text = text.replace(written, SAY[written])
    return text


def speak_all(lines: dict[str, str]) -> dict[str, tuple[pathlib.Path, float]]:
    """Every line to a 24 kHz mono WAV with the SAPI voice, in one PowerShell run. Returns path and length per key."""
    jobs = [{"voice": VOICE, "rate": RATE, "path": str(WORK / f"{k}.wav").replace("\\", "/"), "text": spoken(t)} for k, t in lines.items()]
    (WORK / "speech-jobs.json").write_text(json.dumps(jobs, ensure_ascii=True), encoding="utf-8")
    script = WORK / "speak.ps1"
    script.write_text(
        "param([string]$Jobs)\n"
        "Add-Type -AssemblyName System.Speech\n"
        "$s = New-Object System.Speech.Synthesis.SpeechSynthesizer\n"
        "$fmt = New-Object System.Speech.AudioFormat.SpeechAudioFormatInfo(24000, [System.Speech.AudioFormat.AudioBitsPerSample]::Sixteen, [System.Speech.AudioFormat.AudioChannel]::Mono)\n"
        "foreach ($it in (Get-Content -Raw -Encoding UTF8 $Jobs | ConvertFrom-Json)) {\n"
        "  $s.SelectVoice($it.voice); $s.Rate = [int]$it.rate\n"
        "  $s.SetOutputToWaveFile($it.path, $fmt); $s.Speak($it.text); $s.SetOutputToNull()\n"
        "}\n$s.Dispose()\n", encoding="utf-8")
    rdv.run(["powershell", "-NoProfile", "-ExecutionPolicy", "Bypass", "-File", str(script), "-Jobs", str(WORK / "speech-jobs.json")])
    out = {}
    for k in lines:
        path = WORK / f"{k}.wav"
        with wave.open(str(path)) as w:
            out[k] = (path, w.getnframes() / float(w.getframerate()))
    return out


# ---------------------------------------------------------------- slides
SLIDE_CSS = """
:root { --ink:#0f172a; --muted:#5b6475; --accent:#3b4fd8; --line:#e3e6ee; --card:#ffffff; --bg:#f4f6fb; }
* { box-sizing:border-box; }
body { margin:0; background:var(--bg); color:var(--ink); font-family:"Inter","Segoe UI",system-ui,sans-serif; }
.wrap { padding:72px 96px; height:100vh; display:flex; flex-direction:column; }
.eyebrow { text-transform:uppercase; letter-spacing:.12em; font-size:20px; font-weight:600; color:var(--accent); margin:0 0 10px; }
h1 { font-size:54px; margin:0 0 44px; letter-spacing:-.01em; }
.grid { display:grid; grid-template-columns:repeat(2, 1fr); gap:28px; flex:1; }
.step { background:var(--card); border:1px solid var(--line); border-radius:18px; padding:30px 34px; box-shadow:0 1px 2px rgba(15,23,42,.06); }
.step h2 { font-size:30px; margin:0 0 16px; color:var(--accent); }
.step ul { margin:0; padding-left:26px; font-size:25px; line-height:1.5; color:var(--ink); }
.step li { margin-bottom:6px; }
.foot { margin-top:26px; font-size:17px; color:var(--muted); }
"""


def write_slide(name: str) -> pathlib.Path:
    s = SLIDES[name]
    esc = lambda t: t.replace("&", "&amp;").replace("<", "&lt;").replace(">", "&gt;")  # noqa: E731
    cards = "".join(f'<section class="step" id="{sid}"><h2>{esc(h)}</h2><ul>{"".join(f"<li>{esc(i)}</li>" for i in items)}</ul></section>'
                    for sid, h, items in s["steps"])
    html = (f'<!doctype html><html lang="en"><head><meta charset="utf-8"><title>{esc(s["title"])}</title>'
            f'<link rel="stylesheet" href="{BASE}/lib/inter/inter.css"><style>{SLIDE_CSS}</style></head><body><div class="wrap">'
            f'<p class="eyebrow">AIWealth Advisor · local AI</p><h1>{esc(s["title"])}</h1><div class="grid">{cards}</div>'
            f'<p class="foot">{esc(s["foot"])}</p></div></body></html>')
    path = WORK / f"slide-{name}.html"
    path.write_text(html, encoding="utf-8")
    return path


async def goto(page, target: str) -> None:
    url = write_slide(target[6:]).as_uri() if target.startswith("slide:") else BASE + target
    await page.goto(url, wait_until="domcontentloaded")
    await rdv.settle(page)


# ---------------------------------------------------------------- actions
async def wait_for_reply(page, log_selector: str, before: int, timeout: float = 420.0) -> None:
    start = time.monotonic()
    while time.monotonic() - start < timeout:
        await page.wait_for_timeout(300)
        msgs = page.locator(f"{log_selector} .msg")
        if await msgs.count() >= before + 2:
            last = msgs.last
            if not await last.locator(".skeleton").count() and (await last.inner_text()).strip():
                if await last.locator(".ai-limit, .quiz-options").count() or "error" in (await last.inner_text()).lower():
                    return
    raise TimeoutError("no reply from the assistant")


async def learn(page, ptr, mode: str, question: str):
    """Ask the learning assistant in one mode. Returns (submitted, replied) on the scene clock's monotonic time."""
    ids = {"ask": "modeAsk", "quiz": "modeQuiz", "socratic": "modeTutor"}
    await ptr.click(f"label[for='{ids[mode]}']")
    await page.wait_for_timeout(400)
    await ptr.click("#learnInput")
    await page.locator("#learnInput").fill("")
    await page.locator("#learnInput").type(question, delay=32)
    before = await page.locator(".learn-chat .copilot-log .msg").count()
    await ptr.click(".learn-chat [data-copilot-form] button[type='submit']")
    submitted = time.monotonic()
    await wait_for_reply(page, ".learn-chat .copilot-log", before)
    replied = time.monotonic()
    await page.locator(".learn-chat .copilot-log .msg").last.scroll_into_view_if_needed()
    return submitted, replied


async def copilot(page, ptr, question: str):
    if not await page.locator("#copilotInput").is_visible():
        await ptr.click(".topbar [data-ask-ai]")
        await page.wait_for_timeout(800)
    await ptr.click("#copilotInput")
    await page.locator("#copilotInput").fill("")
    await page.locator("#copilotInput").type(question, delay=32)
    before = await page.locator("#copilotLog .msg").count()
    await ptr.click("[data-copilot-form] button[type='submit']")
    submitted = time.monotonic()
    await wait_for_reply(page, "#copilotLog", before)
    replied = time.monotonic()
    await page.locator("#copilotLog .msg").last.scroll_into_view_if_needed()
    return submitted, replied


async def do_action(page, ptr, action, arg):
    """Performs one beat's action. Returns (submitted, replied) for a model request, else None."""
    if action == "goto":
        await goto(page, arg)
    elif action == "scrollto":
        el = page.locator(arg).first
        box = await el.bounding_box()
        if box:
            delta = box["y"] - 120
            steps = max(8, int(abs(delta)) // 40)
            for _ in range(steps):
                await page.mouse.wheel(0, delta / steps)
                await page.wait_for_timeout(22)
    elif action == "learn":
        return await learn(page, ptr, *arg)
    elif action == "copilot":
        return await copilot(page, ptr, arg)
    else:
        await rdv.do_action(page, ptr, action, arg)
    return None


# ---------------------------------------------------------------- recording
async def record_scene(pw, scene, audio, rehearse=False):
    d = WORK / scene["id"]
    if d.exists():
        shutil.rmtree(d)
    d.mkdir(parents=True)
    browser = await pw.chromium.launch(channel="msedge")
    ctx = await browser.new_context(viewport=rdv.SIZE, device_scale_factor=rdv.DSF, record_video_dir=str(d),
                                    record_video_size=rdv.SIZE, color_scheme="light")
    await ctx.add_init_script(rdv.CURSOR_SCRIPT)
    page = await ctx.new_page()
    t0 = time.monotonic()
    now = lambda: time.monotonic() - t0        # noqa: E731
    errors: list[str] = []
    page.on("pageerror", lambda e: errors.append(str(e)))
    if scene["as"]:
        await rdv.sign_in(page, scene["as"])
    await goto(page, scene["start"])
    ptr = rdv.Pointer(page)
    await page.mouse.move(ptr.x, ptr.y)
    await page.wait_for_timeout(1200)

    lead = max(0.0, now() - rdv.LEAD_IN)
    lines, cuts, beats = [], [], []
    for i, (text, action, arg) in enumerate(scene["beats"]):
        wav, dur = audio.get(f"{scene['id']}-{i:02d}", (None, 0.0))
        try:
            waited = await do_action(page, ptr, action, arg)
            if waited:
                a, b = (w - t0 - lead for w in waited)
                if b - a > KEEP_WAITING + 0.5:
                    cuts.append((a + KEEP_WAITING, b - 0.15, round(b - a, 1)))
                beats.append({"beat": i, "reply_seconds": round(b - a, 1)})
        except Exception as exc:                                      # noqa: BLE001
            errors.append(f"beat {i} {action} {arg!r}: {str(exc)[:200]}")
        start = now() - lead
        if text.strip():
            lines.append((start, str(wav) if wav else None, dur, text))
        hold = rdv.MIN_HOLD if rehearse or not text.strip() else max(rdv.MIN_HOLD, dur + rdv.TAIL)
        if not text.strip():
            hold = 0.7
        await page.wait_for_timeout(int(hold * 1000))
        if rehearse:
            await page.screenshot(path=str(d / f"beat-{i:02d}.png"))
    if rehearse:
        for k, sel in enumerate([".learn-chat .copilot-log .msg.ai", "#copilotLog .msg.ai"]):
            texts = await page.locator(sel).all_inner_texts()
            if texts:
                (d / f"replies-{k}.txt").write_text("\n\n-----\n\n".join(texts), encoding="utf-8")
    length = now() - lead
    video = page.video
    await ctx.close()
    await browser.close()
    raw = pathlib.Path(await video.path()) if video else None
    timing = {"lead": lead, "length": length, "lines": lines, "cuts": cuts, "replies": beats}
    (d / "timing.json").write_text(json.dumps(timing, indent=1), encoding="utf-8")
    return raw, timing, errors


def kept(t: float, cuts) -> float:
    """A scene time on the cut timeline."""
    out = t
    for a, b, _ in cuts:
        if t >= b:
            out -= b - a
        elif t > a:
            out -= t - a
    return out


def encode_scene(scene_id: str, raw: pathlib.Path, timing: dict) -> float:
    lead, length, cuts = timing["lead"], timing["length"], timing["cuts"]
    final_len = kept(length, cuts)
    cues, placed = [], []
    for start, wav, dur, text in timing["lines"]:
        s = kept(start, cuts)
        cues += rdv.split_cues(s, dur, text)
        if wav:
            placed.append((s, wav))
    rdv.write_captions(WORK / scene_id, cues)
    audio = rdv.scene_audio(scene_id, placed, final_len) if placed else None

    # The picture: the kept segments joined, then the captions and a note after each cut.
    segs, t = [], 0.0
    for a, b, _ in cuts:
        segs.append((t, a))
        t = b
    segs.append((t, length))
    parts = [f"[0:v]trim=start={lead + a:.3f}:end={lead + b:.3f},setpts=PTS-STARTPTS[s{k}]" for k, (a, b) in enumerate(segs)]
    chain = "".join(f"[s{k}]" for k in range(len(segs))) + f"concat=n={len(segs)}:v=1:a=0[cat]"
    font = rdv._font()
    notes, t_out = [], 0.0
    for k, (a, b, secs) in enumerate(cuts):
        at = kept(b, cuts)
        text = f"The reply took {secs:.0f} s on this 4-core CPU · the wait is cut".replace(":", "\\:")
        notes.append(f"drawtext=fontfile='{font}':text='{text}':fontsize=30:fontcolor=0xffffff:box=1:boxcolor=0x1e293b@0.82:"
                     f"boxborderw=16:x=(w-text_w)/2:y=34:enable='between(t,{at:.2f},{at + NOTE_SECONDS:.2f})'")
    vf = ",".join([rdv.subtitle_filter(WORK / f"{scene_id}.srt")] + notes)
    graph = ";".join(parts + [chain, f"[cat]{vf}[v]"])
    args = [FFMPEG, "-y", "-loglevel", "error", "-i", str(raw)]
    if audio:
        args += ["-i", str(audio)]
    else:
        args += ["-f", "lavfi", "-i", "anullsrc=r=24000:cl=mono"]
    args += ["-filter_complex", graph, "-map", "[v]", "-map", "1:a", "-t", f"{final_len:.3f}", "-r", "25",
             "-c:v", "libx264", "-preset", "slow", "-crf", "24", "-pix_fmt", "yuv420p",
             "-c:a", "aac", "-b:a", "96k", "-ar", "44100", "-movflags", "+faststart", str(WORK / f"{scene_id}.mp4")]
    rdv.run(args)
    return final_len


def title_card(text: str, number: int, path: pathlib.Path) -> None:
    esc = lambda s: s.replace("'", "").replace(":", "\\:").replace(",", "\\,")  # noqa: E731
    font = rdv._font()
    vf = (f"drawtext=fontfile='{font}':text='{esc(text)}':fontcolor=0x0f3d3a:fontsize=64:x=(w-text_w)/2:y=(h-text_h)/2-30,"
          f"drawtext=fontfile='{font}':text='{esc(CARD_TITLE)}  ·  {number:02d}':fontcolor=0x5f6b68:fontsize=28:x=(w-text_w)/2:y=(h-text_h)/2+50")
    rdv.run([FFMPEG, "-y", "-loglevel", "error", "-f", "lavfi", "-i", f"color=c=0xf3f4f1:s=1920x1080:d={rdv.CARD_SECONDS}",
             "-f", "lavfi", "-i", "anullsrc=r=44100:cl=mono", "-vf", vf, "-t", f"{rdv.CARD_SECONDS}",
             "-c:v", "libx264", "-preset", "slow", "-crf", "24", "-pix_fmt", "yuv420p", "-c:a", "aac", "-b:a", "96k", "-r", "25", str(path)])


def join(made) -> None:
    listing, cues, clock = [], [], 0.0
    for n, m in enumerate(made):
        card = WORK / f"card-{m['id']}.mp4"
        title_card(m["title"], n, card)
        listing.append(card)
        clock += rdv.CARD_SECONDS
        for a, b, text in rdv.read_srt(WORK / f"{m['id']}.srt"):
            cues.append((clock + a, clock + b, text))
        listing.append(WORK / f"{m['id']}.mp4")
        clock += m["seconds"]
    concat = WORK / "concat.txt"
    concat.write_text("\n".join(f"file '{str(p).replace(chr(92), '/')}'" for p in listing), encoding="utf-8")
    OUT.mkdir(parents=True, exist_ok=True)
    final = OUT / f"{STEM}.mp4"
    rdv.run([FFMPEG, "-y", "-loglevel", "error", "-f", "concat", "-safe", "0", "-i", str(concat), "-c", "copy", "-movflags", "+faststart", str(final)])
    rdv.write_captions(OUT / STEM, cues)
    print(f"\n  {final.relative_to(ROOT)}  {clock / 60:.1f} min, {final.stat().st_size / 1_048_576:.1f} MB, {len(cues)} captions")


def ordered_index():
    made = json.loads((WORK / "index.json").read_text(encoding="utf-8"))
    return [made[s["id"]] for s in SCENES if s["id"] in made and (WORK / f"{s['id']}.mp4").exists()]


async def main_async(args) -> int:
    WORK.mkdir(parents=True, exist_ok=True)
    wanted = [w.strip().lower() for w in args.only.split(",")] if args.only else None
    scenes = [s for s in SCENES if not wanted or any(w in s["id"] or w in s["title"].lower() for w in wanted)]

    audio = {}
    if not args.rehearse:
        lines = {f"{s['id']}-{i:02d}": t for s in scenes for i, (t, _, _) in enumerate(s["beats"]) if t.strip()}
        print(f"  speaking {len(lines)} lines with {VOICE}...")
        audio = speak_all(lines)
        print(f"  {sum(d for _, d in audio.values()) / 60:.1f} min of speech\n")

    print("  loading the models into the local AI...")
    for m in ("aiwealth-advisor:7b", "aiwealth-tutor:3b-ft3"):
        warm(m)
    failed = 0
    for config in ("before", "after"):
        group = [s for s in scenes if s["config"] == config]
        if not group:
            continue
        app = start_app(config)
        try:
            async with async_playwright() as pw:
                for scene in group:
                    if scene.get("warm"):
                        warm(scene["warm"])      # loaded beforehand, as keep-alive holds it in normal use
                    raw, timing, errors = await record_scene(pw, scene, audio, args.rehearse)
                    failed += bool(errors)
                    seconds = timing["length"]
                    if not args.rehearse and raw:
                        seconds = encode_scene(scene["id"], raw, timing)
                        index = WORK / "index.json"
                        made = json.loads(index.read_text(encoding="utf-8")) if index.exists() else {}
                        made[scene["id"]] = {"id": scene["id"], "title": scene["title"], "seconds": round(seconds, 2)}
                        index.write_text(json.dumps(made, indent=2), encoding="utf-8")
                    replies = ", ".join(f"{r['reply_seconds']}s" for r in timing["replies"])
                    print(f"  [{'ok ' if not errors else 'ERR'}] {scene['id']:<14} {config:<6} {seconds:5.1f}s  {('replies ' + replies) if replies else ''}")
                    for e in errors[:5]:
                        print(f"        {e}")
        finally:
            stop_app(app)
    if args.rehearse:
        print(f"\n  rehearsal screenshots in {WORK}\\<scene>\\beat-NN.png")
        return 1 if failed else 0
    join(ordered_index())
    return 1 if failed else 0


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
