"""Turn the saved Claude Code transcript into one readable HTML page.

    python build_chat_history.py            -> chat-history.html beside this file

Compacting a long chat replaces the earlier messages in the editor panel with a
summary, but the full transcript stays on disk as JSON lines. This reads it
and keeps what a person said and what Claude answered, with each tool call
reduced to a one-line note. Thinking, tool output and system text are left out.

Messages typed while Claude was still working are stored as "queued_command"
attachments rather than user records, and answers to Claude's multiple-choice
questions come back as tool results; both are kept as the person's messages.
"""

import datetime
import html
import json
import pathlib
import re
import sys

SESSION = "0dc7ffe7-66c9-46e7-b658-59877c3bcef4"   # the AI Wealth Simulator chat, 25-28 Sep 2026
SRC = (pathlib.Path.home() / ".claude" / "projects"
       / "f--Dhruv-Dhruv-Msc-IT-netsentry" / f"{SESSION}.jsonl")
OUT = pathlib.Path(__file__).with_name("chat-history.html")

SKIP_PREFIXES = ("<system-reminder>", "<local-command", "<command-name>",
                 "<command-message>", "Caveat:", "[Request interrupted",
                 # Notices the tools sent (background tasks, helper agents), not things the person typed.
                 "<task-notification>", "[SYSTEM NOTIFICATION", "<agent-message", "Another Claude session sent")


def _local(stamp: str) -> str:
    """The transcript stores UTC; show the time on this machine's clock."""
    try:
        t = datetime.datetime.fromisoformat(stamp.replace("Z", "+00:00"))
    except ValueError:
        return ""
    return t.astimezone().strftime("%Y-%m-%d %H:%M")


def user_text(content):
    if isinstance(content, str):
        return content, 0
    parts, images = [], 0
    for block in content:
        if block.get("type") == "text":
            parts.append(block.get("text", ""))
        elif block.get("type") == "image":
            images += 1
    return "\n".join(parts), images


def main() -> int:
    src = pathlib.Path(sys.argv[1]) if len(sys.argv) > 1 else SRC
    turns, questions = [], set()

    def add_user(when, text, images=0):
        # Pasted text arrives wrapped in <pasted_content id="..."> tags; show just the text.
        text = re.sub(r"</?pasted_content[^>]*>", "", text).strip()
        if images:
            text += f"\n\n*[{images} image(s) attached]*"
        # A message queued twice shows up twice; keep one.
        last = next((t for t in reversed(turns) if t[0] == "user"), None)
        if text and not (last and last[2] == text):
            turns.append(("user", when, text))

    for line in src.read_text(encoding="utf-8").splitlines():
        try:
            rec = json.loads(line)
        except ValueError:
            continue
        kind, msg = rec.get("type"), rec.get("message") or {}
        when = _local(rec.get("timestamp") or "")
        if rec.get("isSidechain"):
            continue
        att = rec.get("attachment") or {}
        if kind == "attachment" and att.get("type") == "queued_command" and (att.get("origin") or {}).get("kind") == "human":
            text, images = user_text(att.get("prompt") or [])
            if not text.strip().startswith(SKIP_PREFIXES):
                add_user(when, text, images)
            continue
        if kind == "user" and isinstance(msg.get("content"), list):
            for block in msg["content"]:
                if block.get("type") == "tool_result" and block.get("tool_use_id") in questions:
                    answer, _ = user_text(block.get("content") or "")
                    add_user(when, "**Answered:** " + answer.replace("User has answered your questions:", "").strip())
        if kind == "user" and not rec.get("isMeta"):
            text, images = user_text(msg.get("content"))
            text = text.strip()
            if rec.get("isCompactSummary"):
                turns.append(("summary", when, text))
                continue
            if not text and not images:
                continue
            if text.startswith(SKIP_PREFIXES):
                continue
            if images:
                text += f"\n\n*[{images} image(s) attached]*"
            turns.append(("user", when, text))
        elif kind == "assistant" and not rec.get("isSidechain"):
            for block in msg.get("content") or []:
                if block.get("type") == "text" and block.get("text", "").strip():
                    turns.append(("claude", when, block["text"].strip()))
                elif block.get("type") == "tool_use" and block.get("name") == "AskUserQuestion":
                    questions.add(block.get("id"))
                    asked = [f"**{q.get('question', '')}**\n\n" + "\n".join(f"- {o.get('label', '')}: {o.get('description', '')}" for o in q.get("options") or [])
                             for q in (block.get("input") or {}).get("questions") or []]
                    turns.append(("claude", when, "\n\n".join(asked)))
                elif block.get("type") == "tool_use":
                    inp = block.get("input") or {}
                    note = (inp.get("description") or inp.get("file_path")
                            or inp.get("pattern") or inp.get("skill") or "")
                    turns.append(("tool", when, f"{block.get('name')}: {note}"))

    rows, last_day = [], ""
    for who, when, text in turns:
        day = when[:10]
        if day and day != last_day:
            rows.append(f'<h2 class="day">{html.escape(day)}</h2>')
            last_day = day
        if who == "tool":
            rows.append(f'<div class="tool">{html.escape(text)}</div>')
            continue
        label = {"user": "You", "claude": "Claude",
                 "summary": "Summary (chat was compacted here)"}[who]
        rows.append(
            f'<div class="msg {who}"><div class="who">{label}'
            f'<span>{html.escape(when[11:])}</span></div>'
            f'<div class="md">{html.escape(text)}</div></div>')

    page = TEMPLATE.replace("__ROWS__", "\n".join(rows)).replace(
        "__COUNT__", str(sum(1 for t in turns if t[0] == "user")))
    OUT.write_text(page, encoding="utf-8")
    print(f"{OUT}  ({len(turns)} entries)")
    return 0


TEMPLATE = """<!doctype html>
<html lang="en"><head><meta charset="utf-8">
<meta name="viewport" content="width=device-width, initial-scale=1">
<title>AI Wealth Simulator chat</title>
<script src="https://cdn.jsdelivr.net/npm/marked@12/marked.min.js"></script>
<style>
:root{--bg:#f6f7f9;--fg:#1b1f24;--muted:#5d6670;--card:#fff;--you:#e8f0fe;--line:#dde1e6;--code:#eef0f3}
@media (prefers-color-scheme:dark){:root{--bg:#0f1318;--fg:#e4e8ec;--muted:#8d97a3;--card:#171c23;--you:#1a2636;--line:#2a313a;--code:#222933}}
body{margin:0;background:var(--bg);color:var(--fg);font:15px/1.55 system-ui,Segoe UI,sans-serif}
main{max-width:900px;margin:0 auto;padding:24px 16px 80px}
header{position:sticky;top:0;background:var(--bg);padding:12px 0;border-bottom:1px solid var(--line);z-index:1}
header h1{font-size:18px;margin:0 0 8px}
input{width:100%;box-sizing:border-box;padding:8px 10px;border:1px solid var(--line);border-radius:6px;background:var(--card);color:var(--fg)}
.day{font-size:13px;color:var(--muted);margin:28px 0 8px;text-transform:uppercase;letter-spacing:.05em}
.msg{background:var(--card);border:1px solid var(--line);border-radius:8px;padding:10px 14px;margin:10px 0;overflow-wrap:anywhere}
.msg.user{background:var(--you)}
.msg.summary{border-style:dashed}
.who{font-weight:600;font-size:13px;margin-bottom:4px}
.who span{font-weight:400;color:var(--muted);margin-left:8px}
.tool{font:12px/1.4 ui-monospace,Consolas,monospace;color:var(--muted);margin:2px 0 2px 14px}
.md pre{background:var(--code);padding:8px;border-radius:6px;overflow-x:auto}
.md code{background:var(--code);padding:1px 4px;border-radius:4px;font-size:13px}
.md table{border-collapse:collapse}.md td,.md th{border:1px solid var(--line);padding:4px 8px}
.hide{display:none}
label{font-size:13px;color:var(--muted)}
</style></head><body><main>
<header><h1>AI Wealth Simulator chat history &middot; __COUNT__ messages from you</h1>
<input id="q" type="search" placeholder="Filter messages...">
<label><input type="checkbox" id="tools" style="width:auto"> show tool steps</label></header>
__ROWS__
</main><script>
if (window.marked) document.querySelectorAll('.md').forEach(el => {
  el.innerHTML = marked.parse(el.textContent, { breaks: true });   // keep single line breaks (pasted lists, trees)
}); else document.querySelectorAll('.md').forEach(el => el.style.whiteSpace = 'pre-wrap');
const tools = document.getElementById('tools');
const apply = () => {
  const q = document.getElementById('q').value.toLowerCase();
  document.querySelectorAll('.msg').forEach(m =>
    m.classList.toggle('hide', q && !m.textContent.toLowerCase().includes(q)));
  document.querySelectorAll('.tool').forEach(t =>
    t.classList.toggle('hide', !tools.checked || (q && !t.textContent.toLowerCase().includes(q))));
};
document.getElementById('q').oninput = apply; tools.onchange = apply; apply();
</script></body></html>"""

if __name__ == "__main__":
    raise SystemExit(main())
