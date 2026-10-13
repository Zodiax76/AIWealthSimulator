// AI Wealth Simulator page behaviours. Every page works without JavaScript; this only makes it friendlier.
// theme.js (in <head>) has already applied the theme and the hide-amounts choice before the page was drawn.
const AIW = window.AIW || {};
const escapeHtml = s => String(s).replace(/[&<>"']/g, c => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;" }[c]));

// ------------------------------------------------------------------ AI chats: the copilot drawer and the learning assistant
// Each chat panel works the same way; the drawer (#copilot) also answers "Ask AI" buttons anywhere on the page.
function startChat(root, isDrawer) {
  const log = root.querySelector(".copilot-log");
  const input = root.querySelector("textarea");
  const token = root.querySelector('input[name="__RequestVerificationToken"]').value;
  const history = [];
  let busy = false;

  // Minimal Markdown: paragraphs, "- " bullets and **bold**. Everything is escaped first.
  function render(text) {
    const inline = t => t.replace(/\*\*(.+?)\*\*/g, "<strong>$1</strong>");
    let html = "", inList = false;
    for (const raw of escapeHtml(text).split("\n")) {
      const line = raw.trim(), bullet = line.match(/^[-*•]\s+(.*)/);
      if (bullet) { if (!inList) { html += "<ul>"; inList = true; } html += `<li>${inline(bullet[1])}</li>`; continue; }
      if (inList) { html += "</ul>"; inList = false; }
      if (line) html += `<p>${inline(line.replace(/^#+\s+/, ""))}</p>`;
    }
    return html + (inList ? "</ul>" : "");
  }

  function addMessage(role, html) {
    const el = document.createElement("div");
    el.className = `msg ${role}`;
    el.innerHTML = `<span class="who">${role === "user" ? "You" : "Assistant"}</span><div class="body">${html}</div>`;
    log.appendChild(el);
    log.scrollTop = log.scrollHeight;
    return el;
  }

  const toolSummary = c => {
    try {
      const out = JSON.parse(c.output);
      return out.error ? `error: ${out.error}`
        : out.probability_percent !== undefined ? `${out.probability_percent}% chance`
        : out.impact !== undefined ? `impact ₹${Math.round(out.impact).toLocaleString("en-IN")}`
        : "portfolio loaded";
    } catch { return "done"; }
  };

  // Every answer has the same frame: what the assistant found, the simulator data behind it, and the limitation.
  // A quiz question: options as buttons; choosing one reveals the answer, the explanation and the passages.
  function showQuiz(el, reply) {
    const q = reply.quiz;
    let html = `<p class="ai-section"><i class="bi bi-ui-checks"></i> Quiz · ${escapeHtml(q.level)}</p><p class="fw-semibold">${escapeHtml(q.question)}</p><div class="quiz-options">`;
    q.options.forEach((o, i) => { html += `<button type="button" class="quiz-option" data-i="${i}"><span class="quiz-key">${"ABCD"[i]}</span> ${escapeHtml(o)}</button>`; });
    html += `</div><div class="quiz-result d-none" aria-live="polite"></div>`;
    el.querySelector(".body").innerHTML = html;
    const result = el.querySelector(".quiz-result");
    el.querySelectorAll(".quiz-option").forEach(b => b.addEventListener("click", () => {
      const chosen = Number(b.dataset.i), right = chosen === q.answer_index;
      el.querySelectorAll(".quiz-option").forEach(x => {
        x.disabled = true;
        x.dataset.answered = "1";
        if (Number(x.dataset.i) === q.answer_index) x.classList.add("correct");
        else if (x === b) x.classList.add("wrong");
      });
      let more = `<p class="mt-2 mb-1"><strong>${right ? "Right." : `Not quite: the answer is ${"ABCD"[q.answer_index]}.`}</strong> ${escapeHtml(q.explanation)}</p>`;
      const cites = reply.citations || [];
      if (cites.length) {
        more += `<p class="ai-section mt-2"><i class="bi bi-journal-text"></i> From these passages</p><ol class="citations">`;
        for (const c of cites) more += `<li><span class="cite-label">${escapeHtml(c.label)}</span> <strong>${escapeHtml(c.title || c.docKey)}</strong>${c.section ? ` <span class="text-muted-2">${escapeHtml(c.section)}</span>` : ""}<blockquote>${escapeHtml(c.quote)}</blockquote></li>`;
        more += "</ol>";
      }
      more += `<p class="ai-limit"><i class="bi bi-info-circle"></i> Written on this PC by ${escapeHtml(reply.model || "the local model")} from the passages above. Education, not investment advice.</p>`;
      result.innerHTML = more;
      result.classList.remove("d-none");
      document.dispatchEvent(new Event("aiw:content"));
    }));
    log.scrollTop = log.scrollHeight;
  }

  function showReply(el, reply) {
    if (reply.quiz) { showQuiz(el, reply); return; }
    const calls = reply.toolCalls || [];
    const unverified = reply.unverifiedFigures || [];
    let html = `<p class="ai-section"><i class="bi bi-lightbulb"></i> What I found</p>${render(reply.text)}`;
    if (unverified.length)
      html += `<p class="small unverified">Check these figures. They didn't come from a simulator calculation: ${unverified.map(escapeHtml).join(", ")}</p>`;
    // A cited answer (the learning assistant): each source as the knowledge base stores it, checked by the server.
    const cites = reply.citations || [];
    if (cites.length) {
      html += `<p class="ai-section mt-2"><i class="bi bi-journal-text"></i> Sources</p><ol class="citations">`;
      for (const c of cites)
        html += `<li><span class="cite-label">${escapeHtml(c.label)}</span> <strong>${escapeHtml(c.title || c.docKey)}</strong> <span class="text-muted-2">v${escapeHtml(c.versionNo)}` +
          `${c.section ? " · " + escapeHtml(c.section) : ""}${c.pageNumber ? " · page " + escapeHtml(c.pageNumber) : ""} · chunk ${escapeHtml(c.chunkId)}</span>` +
          `<blockquote>${escapeHtml(c.quote)}</blockquote></li>`;
      html += "</ol>";
    }
    for (const n of reply.notes || []) html += `<p class="small text-muted-2"><i class="bi bi-info-circle"></i> ${escapeHtml(n)}</p>`;
    if (calls.length) {
      html += `<p class="ai-section mt-2"><i class="bi bi-database"></i> Data behind this</p><div class="tool-calls">`;
      for (const c of calls)
        html += `<details class="tool-call"><summary><code>${escapeHtml(c.name)}</code> → ${escapeHtml(toolSummary(c))}</summary><pre>${escapeHtml(c.input)}\n\n${escapeHtml(c.output)}</pre></details>`;
      html += "</div>";
    }
    html += `<p class="ai-limit"><i class="bi bi-info-circle"></i> <strong>Important limitation:</strong> synthetic data and the simulator's own calculations. For learning, not investment advice.` +
      (reply.outcome === "Blocked" ? " Stopped by the app's checks before any model was asked."
        : reply.outcome === "Abstained" && reply.source !== "local" ? " No model was asked: the knowledge base had nothing close enough to the question."
        : reply.source === "local" ? ` Answered on this PC by ${escapeHtml(reply.model || "AIWealth Advisor")}.` : " Answered by the rule-based mock mode.") + "</p>";
    el.querySelector(".body").innerHTML = html;
    log.scrollTop = log.scrollHeight;
    document.dispatchEvent(new Event("aiw:content"));
  }

  async function call(url, body) {
    const res = await fetch(url, {
      method: "POST",
      headers: { "Content-Type": "application/json", "RequestVerificationToken": token },
      body: body ? JSON.stringify(body) : null,
    });
    if (res.status === 429) throw new Error("You're sending requests quickly. Wait a minute and try again.");
    if (!res.ok) throw new Error("The assistant hit an error. Try again.");
    return res.json();
  }

  async function run(label, url, body) {
    if (busy) return;
    busy = true;
    root.querySelectorAll("button:not(.btn-close), textarea").forEach(b => b.disabled = true);
    if (label) addMessage("user", escapeHtml(label));
    const reply = addMessage("ai", '<span class="skeleton line-80"></span><span class="skeleton line-60"></span><span class="skeleton line-40"></span><span class="visually-hidden">Working</span>');
    try {
      const data = await call(url, body);
      showReply(reply, data);
      if (body?.question) history.push({ role: "user", text: body.question }, { role: "assistant", text: data.text });
    } catch (e) {
      reply.querySelector(".body").innerHTML = `<p>${escapeHtml(e.message)}</p>`;
    } finally {
      busy = false;
      root.querySelectorAll("button:not([data-answered]), textarea").forEach(b => b.disabled = false);
    }
  }

  // The learning assistant's mode switch: quizzes and tutoring are single-turn, so they send no history.
  const mode = () => root.querySelector('[name="learnMode"]:checked')?.value || "ask";
  const hints = { ask: ["Ask a question; the answer cites its sources.", "Ask about an investing idea or the simulator…"],
    quiz: ["Name a topic; you get one multiple-choice question about it.", "A topic, for example: exit load"],
    socratic: ["Say what you think or ask; the tutor answers with a question that leads you on.", "What you think, for example: an exit load is a yearly fee"] };
  root.querySelectorAll('[name="learnMode"]').forEach(r => r.addEventListener("change", () => {
    const m = mode();
    root.querySelector("[data-learn-level]")?.classList.toggle("d-none", m !== "quiz");
    const hint = root.querySelector("[data-learn-hint]");
    if (hint) hint.textContent = hints[m][0];
    input.placeholder = hints[m][1];
  }));
  const ask = question => {
    const m = mode();
    if (m === "ask") return run(question, root.dataset.askUrl, { question, history: history.slice(-12) });
    const level = root.querySelector('[name="learnLevel"]')?.value;
    return run(m === "quiz" ? `Quiz me (${level}): ${question}` : question, root.dataset.askUrl, { question, history: [], mode: m, level });
  };
  if (isDrawer) AIW.ask = ask;

  root.querySelector("[data-copilot-insights]")?.addEventListener("click", () => run("Review my portfolio", root.dataset.insightsUrl));
  root.querySelectorAll("[data-copilot-ask]").forEach(b => b.addEventListener("click", () => ask(b.textContent.trim())));
  root.querySelector("[data-copilot-form]").addEventListener("submit", e => {
    e.preventDefault();
    const q = input.value.trim();
    if (q.length < 2) return;
    input.value = "";
    ask(q);
  });
  input.addEventListener("keydown", e => {
    if (e.key === "Enter" && !e.shiftKey) { e.preventDefault(); root.querySelector("[data-copilot-form]").requestSubmit(); }
  });

  if (!isDrawer) return;
  // "Ask AI" anywhere: open the drawer; with data-ask-ai="a question", ask it straight away;
  // data-ask-ai-insights runs "Explain my portfolio".
  const drawer = document.getElementById("aiDrawer");
  document.addEventListener("click", e => {
    const b = e.target.closest("[data-ask-ai], [data-ask-ai-insights]");
    if (!b || root.contains(b)) return;
    e.preventDefault();
    if (drawer && window.bootstrap) window.bootstrap.Offcanvas.getOrCreateInstance(drawer).show();
    if (b.hasAttribute("data-ask-ai-insights")) run("Review my portfolio", root.dataset.insightsUrl);
    else if (b.dataset.askAi) ask(b.dataset.askAi);
    else setTimeout(() => input.focus(), 250);
  });
}
if (document.getElementById("copilot")) startChat(document.getElementById("copilot"), true);
document.querySelectorAll("[data-ai-chat]").forEach(el => startChat(el, false));

// ------------------------------------------------------------------ hide amounts (the eye in the top bar)
(() => {
  const money = /[−-]?₹\s?\d[\d,]*(?:\.\d+)?(?:\s?(?:L|Cr|K|lakh|crore)\b)?/g;
  const skip = new Set(["SCRIPT", "STYLE", "TEXTAREA", "INPUT", "OPTION", "SELECT", "CODE", "PRE", "KBD"]);

  // Wrap each rupee figure once, so it can be swapped for "₹ ••••" and back. The real value stays in data-v.
  function wrap(scope) {
    const walker = document.createTreeWalker(scope, NodeFilter.SHOW_TEXT, {
      acceptNode: n => !n.nodeValue.includes("₹") || skip.has(n.parentNode.nodeName) || n.parentNode.closest(".amt, .no-mask, .search-modal")
        ? NodeFilter.FILTER_REJECT : NodeFilter.FILTER_ACCEPT,
    });
    const nodes = [];
    while (walker.nextNode()) nodes.push(walker.currentNode);
    for (const node of nodes) {
      const text = node.nodeValue, frag = document.createDocumentFragment();
      let last = 0;
      for (const m of text.matchAll(money)) {
        frag.append(text.slice(last, m.index));
        const span = document.createElement("span");
        span.className = "amt";
        span.dataset.v = m[0];
        span.textContent = m[0];
        frag.append(span);
        last = m.index + m[0].length;
      }
      if (last === 0) continue;
      frag.append(text.slice(last));
      node.replaceWith(frag);
    }
  }

  function apply() {
    const hidden = AIW.amountsHidden?.() ?? false;
    document.querySelectorAll(".amt").forEach(s => {
      s.textContent = hidden ? (s.dataset.v.startsWith("−") || s.dataset.v.startsWith("-") ? "−₹ ••••" : "₹ ••••") : s.dataset.v;
      s.classList.toggle("masked", hidden);
    });
    document.querySelectorAll("[data-toggle-amounts]").forEach(b => {
      b.setAttribute("aria-pressed", String(hidden));
      b.setAttribute("aria-label", hidden ? "Show amounts" : "Hide amounts");
      b.querySelector(".bi").className = hidden ? "bi bi-eye-slash" : "bi bi-eye";
      const tip = window.bootstrap?.Tooltip.getInstance(b);
      tip?.setContent({ ".tooltip-inner": hidden ? "Show amounts" : "Hide amounts" });
    });
  }

  wrap(document.body);
  apply();
  document.addEventListener("aiw:content", () => { wrap(document.body); apply(); });
  window.addEventListener("aiw:amounts", apply);
  document.querySelectorAll("[data-toggle-amounts]").forEach(b =>
    b.addEventListener("click", () => AIW.setAmountsHidden?.(!AIW.amountsHidden())));
})();

// ------------------------------------------------------------------ theme menu
(() => {
  const icons = { light: "bi-sun", dark: "bi-moon-stars", system: "bi-circle-half" };
  const show = () => {
    const choice = AIW.theme?.() ?? "system";
    document.querySelectorAll("[data-theme-icon]").forEach(i => i.className = `bi ${icons[choice]}`);
    document.querySelectorAll("[data-set-theme]").forEach(b => b.classList.toggle("active", b.dataset.setTheme === choice));
    document.querySelectorAll("[data-theme-choice]").forEach(r => r.checked = r.value === choice);
  };
  document.addEventListener("click", e => {
    const set = e.target.closest("[data-set-theme]");
    if (set) AIW.setTheme?.(set.dataset.setTheme);
    if (e.target.closest("[data-cycle-theme]"))
      AIW.setTheme?.(document.documentElement.getAttribute("data-bs-theme") === "dark" ? "light" : "dark");
  });
  document.addEventListener("change", e => {
    if (e.target.matches("[data-theme-choice]")) AIW.setTheme?.(e.target.value);
    if (e.target.matches("[data-hide-amounts-choice]")) AIW.setAmountsHidden?.(e.target.checked);
  });
  window.addEventListener("aiw:theme", show);
  window.addEventListener("aiw:amounts", () => document.querySelectorAll("[data-hide-amounts-choice]").forEach(c => c.checked = AIW.amountsHidden()));
  show();
  document.querySelectorAll("[data-hide-amounts-choice]").forEach(c => c.checked = AIW.amountsHidden?.() ?? false);
})();

// ------------------------------------------------------------------ Ctrl+K search
(() => {
  const modalEl = document.getElementById("searchModal");
  if (!modalEl || !window.bootstrap) return;
  const modal = window.bootstrap.Modal.getOrCreateInstance(modalEl);
  const input = document.getElementById("searchInput");
  const list = document.getElementById("searchResults");
  let items = [], selected = -1, timer = 0, seq = 0;

  const typing = el => el && (el.isContentEditable || ["INPUT", "TEXTAREA", "SELECT"].includes(el.tagName));
  document.addEventListener("keydown", e => {
    if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === "k") { e.preventDefault(); modal.show(); }
    else if (e.key === "/" && !typing(document.activeElement) && !modalEl.classList.contains("show")) { e.preventDefault(); modal.show(); }
  });

  function select(i) {
    selected = items.length ? (i + items.length) % items.length : -1;
    items.forEach((a, n) => a.setAttribute("aria-selected", String(n === selected)));
    if (selected >= 0) { items[selected].scrollIntoView({ block: "nearest" }); input.setAttribute("aria-activedescendant", items[selected].id); }
  }

  async function search() {
    const mine = ++seq;
    let hits = [];
    try {
      const res = await fetch(`${modalEl.dataset.searchUrl}?q=${encodeURIComponent(input.value.trim())}`, { headers: { Accept: "application/json" } });
      if (res.ok) hits = await res.json();
    } catch { /* offline: show nothing */ }
    if (mine !== seq) return;   // a newer search has started
    let html = "", group = "";
    hits.forEach((h, i) => {
      if (h.kind !== group) { group = h.kind; html += `<li class="group" role="presentation">${escapeHtml(group)}</li>`; }
      html += `<li role="presentation"><a id="sr${i}" role="option" href="${escapeHtml(h.url)}"><i class="bi bi-${escapeHtml(h.icon)}" aria-hidden="true"></i><span>${escapeHtml(h.title)}<span class="sub">${escapeHtml(h.sub)}</span></span></a></li>`;
    });
    list.innerHTML = html || `<li class="none">Nothing matches “${escapeHtml(input.value.trim())}”.</li>`;
    items = [...list.querySelectorAll("a")];
    input.setAttribute("aria-expanded", String(items.length > 0));
    select(0);
  }

  modalEl.addEventListener("shown.bs.modal", () => { input.focus(); input.select(); search(); });
  input.addEventListener("input", () => { clearTimeout(timer); timer = setTimeout(search, 140); });
  input.addEventListener("keydown", e => {
    if (e.key === "ArrowDown") { e.preventDefault(); select(selected + 1); }
    else if (e.key === "ArrowUp") { e.preventDefault(); select(selected - 1); }
    else if (e.key === "Enter" && selected >= 0) { e.preventDefault(); location.href = items[selected].href; }
  });
})();

// ------------------------------------------------------------------ small page behaviours
(() => {
  // Ask before destructive actions: <button data-confirm="Remove this nominee?">, in a proper dialog.
  const confirmEl = document.getElementById("confirmModal");
  let pending = null;
  document.addEventListener("click", e => {
    const el = e.target.closest("[data-confirm]");
    if (!el || el.dataset.confirmed === "1") return;
    e.preventDefault();
    if (!confirmEl || !window.bootstrap) { if (window.confirm(el.dataset.confirm)) proceed(el); return; }
    pending = el;
    confirmEl.querySelector("[data-confirm-text]").textContent = el.dataset.confirm;
    window.bootstrap.Modal.getOrCreateInstance(confirmEl).show();
  });
  confirmEl?.querySelector("[data-confirm-ok]").addEventListener("click", () => {
    window.bootstrap.Modal.getOrCreateInstance(confirmEl).hide();
    if (pending) proceed(pending);
    pending = null;
  });
  function proceed(el) {
    el.dataset.confirmed = "1";
    if (el.form && (el.type === "submit" || el.tagName === "BUTTON")) el.form.requestSubmit(el);
    else if (el.href) location.href = el.href;
    else el.click();
    setTimeout(() => delete el.dataset.confirmed, 0);
  }

  // A spinner on the button that submitted a form, so a slow save doesn't look like nothing happened.
  document.addEventListener("submit", e => {
    setTimeout(() => {
      if (e.defaultPrevented) return;   // client-side validation stopped the submit
      const button = e.submitter || e.target.querySelector("button[type=submit], button:not([type])");
      if (button && !button.hasAttribute("data-no-busy")) button.classList.add("is-busy");
    }, 0);
  });

  document.querySelectorAll("[data-print]").forEach(b => b.addEventListener("click", () => window.print()));

  // "Go back" on the error pages: the browser history when there is one, otherwise the link's own address.
  document.querySelectorAll("[data-history-back]").forEach(a => a.addEventListener("click", e => {
    if (history.length > 1) { e.preventDefault(); history.back(); }
  }));

  // Filters that apply as soon as they change: <form data-auto-submit>.
  document.querySelectorAll("form[data-auto-submit]").forEach(form => {
    let t = 0;
    form.addEventListener("change", e => { if (!e.target.matches("[type=search], [type=text]")) form.requestSubmit(); });
    form.querySelectorAll("[type=search]").forEach(i => i.addEventListener("input", () => { clearTimeout(t); t = setTimeout(() => form.requestSubmit(), 450); }));
  });

  // "Ask AI" buttons only work where the assistant is (investment-ready clients); elsewhere they're hidden.
  if (!document.getElementById("copilot"))
    document.querySelectorAll("[data-ask-ai], [data-ask-ai-insights]").forEach(b => b.hidden = true);

  // Goal presets fill in the name, ready to edit.
  document.querySelectorAll("[data-goal-preset]").forEach(b => b.addEventListener("click", () => {
    const name = document.getElementById("Name");
    if (!name) return;
    name.value = b.dataset.goalPreset;
    name.focus();
    document.querySelectorAll("[data-goal-preset]").forEach(x => x.classList.toggle("active", x === b));
  }));

  // Assisted edits: every field remembers what the client had. A changed field is highlighted with "Was: ..." under it,
  // and the reason box lists the changes, so an admin edit never looks like an ordinary one.
  document.querySelectorAll("[data-assist-fields]").forEach(box => {
    const form = box.closest("form");
    const list = box.querySelector("[data-assist-changes]");
    const fields = [...form.querySelectorAll("input, select, textarea")].filter(f =>
      f.name && !f.name.startsWith("Assist.") && f.name !== "__RequestVerificationToken" && !["hidden", "file", "submit", "button"].includes(f.type));
    const text = f => f.type === "checkbox" || f.type === "radio" ? (f.checked ? "Yes" : "No")
      : f.tagName === "SELECT" ? (f.selectedOptions[0]?.text ?? "") : f.value;
    const mask = (f, v) => /AccountNumber/i.test(f.name) && v.length > 4 ? "••••" + v.slice(-4) : v;
    const label = f => (form.querySelector(`label[for="${f.id}"]`)?.textContent || f.name).replace(/\s+/g, " ").trim();
    fields.forEach(f => f.dataset.original = text(f));

    const update = () => {
      const changed = [];
      fields.forEach(f => {
        const now = text(f), was = f.dataset.original, differs = now !== was;
        f.classList.toggle("assist-changed", differs);
        let hint = f.parentElement.querySelector(":scope > .was-hint");
        if (differs) {
          if (!hint) { hint = document.createElement("div"); hint.className = "was-hint"; f.insertAdjacentElement("afterend", hint); }
          hint.textContent = `Was: ${mask(f, was) || "(empty)"}`;
          if (!/ConfirmAccountNumber/i.test(f.name)) changed.push(`<li><strong>${escapeHtml(label(f))}</strong>: ${escapeHtml(mask(f, was) || "(empty)")} → ${escapeHtml(mask(f, now) || "(empty)")}</li>`);
        } else hint?.remove();
      });
      list.hidden = changed.length === 0;
      list.innerHTML = `<p class="mb-1 fw-semibold"><i class="bi bi-pencil-square"></i> You are changing ${changed.length} field${changed.length === 1 ? "" : "s"} on the client's behalf</p><ul class="mb-0">${changed.join("")}</ul>`;
    };
    form.addEventListener("input", update);
    form.addEventListener("change", update);
  });

  // Compare tray on the explorer: shows once something is ticked, allows at most three, compares from two.
  document.querySelectorAll("[data-compare-form]").forEach(form => {
    const tray = form.querySelector("[data-compare-tray]");
    const label = form.querySelector("[data-compare-count]");
    const go = form.querySelector("[data-compare-go]");
    const update = () => {
      const ticked = form.querySelectorAll("input[name=ids]:checked").length;
      tray.classList.toggle("show", ticked > 0);
      go.disabled = ticked < 2;
      label.textContent = ticked < 2 ? `${ticked} selected · pick one more` : `${ticked} selected`;
      form.querySelectorAll("input[name=ids]:not(:checked)").forEach(i => i.disabled = ticked >= 3);
    };
    form.addEventListener("change", update);
    update();
  });

  // The style guide's sample buttons (Home/Design) say what each style is for, in a toast like a real message.
  const region = document.querySelector(".toast-region");
  document.querySelectorAll("[data-demo]").forEach(button => button.addEventListener("click", () => {
    if (!region || !window.bootstrap) return;
    const good = button.dataset.demoTone === "good";
    const toast = document.createElement("div");
    toast.className = `toast app-toast ${good ? "good" : "info"}`;
    toast.setAttribute("role", "status");
    toast.innerHTML = `<div class="toast-body"><i class="bi bi-${good ? "check-circle-fill" : "info-circle-fill"}" aria-hidden="true"></i><span>${escapeHtml(button.dataset.demo)}</span><button type="button" class="btn-close" data-bs-dismiss="toast" aria-label="Close"></button></div>`;
    region.append(toast);
    toast.addEventListener("hidden.bs.toast", () => toast.remove());
    window.bootstrap.Toast.getOrCreateInstance(toast, { delay: 6000 }).show();
  }));
  // A sample range switch: the pressed button moves, as on the real charts.
  document.querySelectorAll("[data-demo-seg]").forEach(seg => seg.addEventListener("click", e => {
    const picked = e.target.closest("button");
    if (picked) seg.querySelectorAll("button").forEach(b => b.setAttribute("aria-pressed", String(b === picked)));
  }));

  if (window.bootstrap) {
    document.querySelectorAll('[data-bs-toggle="tooltip"]').forEach(el => new window.bootstrap.Tooltip(el));
    document.querySelectorAll(".toast[data-autohide]").forEach(el => window.bootstrap.Toast.getOrCreateInstance(el, { delay: 6000 }).show());
  }
})();

// ------------------------------------------------------------------ charts
// <canvas data-chart='{"type":"line","labels":[...],"series":[{"label":"NAV","data":[...]}],"money":true}'>.
// Colours come from the CSS tokens, so the charts follow the light or dark theme.
(() => {
  if (!window.Chart) return;
  const css = name => getComputedStyle(document.documentElement).getPropertyValue(name).trim();
  const rupees = v => AIW.amountsHidden?.() ? "₹ ••••" : "₹" + Number(v).toLocaleString("en-IN", { maximumFractionDigits: 0 });
  const compact = v => {
    if (AIW.amountsHidden?.()) return "₹ ••";
    const a = Math.abs(v);
    return a >= 1e7 ? `₹${(v / 1e7).toFixed(1)} Cr` : a >= 1e5 ? `₹${(v / 1e5).toFixed(1)} L` : a >= 1e3 ? `₹${(v / 1e3).toFixed(0)}K` : `₹${v}`;
  };
  const charts = [];

  function build(canvas) {
    const spec = JSON.parse(canvas.dataset.chart);
    const palette = [css("--accent"), css("--asset-equity"), css("--asset-hybrid"), css("--asset-debt"), css("--asset-gold"), css("--asset-liquid"), css("--asset-other")];
    const ink = css("--muted"), grid = css("--line"), surface = css("--surface");
    const money = spec.money === true, pct = spec.percent === true;
    const round = spec.type === "doughnut" || spec.type === "pie";
    const fmt = v => money ? rupees(v) : pct ? `${Number(v).toFixed(1)}%` : Number(v).toLocaleString("en-IN");
    Chart.defaults.font.family = "Inter, 'Segoe UI', system-ui, sans-serif";
    Chart.defaults.color = ink;

    // An optional window on the data: spec.ranges = {"1Y": firstIndex, ...}, chosen by data-range on the canvas.
    const start = spec.ranges && canvas.dataset.range ? (spec.ranges[canvas.dataset.range] ?? 0) : 0;
    const chart = new Chart(canvas, {
      type: spec.type,
      data: {
        labels: spec.labels.slice(start),
        datasets: spec.series.map((s, i) => {
          const colour = s.colour === "accent" ? palette[0] : s.colour || palette[i % palette.length];
          return {
            label: s.label,
            data: s.data.slice(start),
            borderColor: round ? surface : colour,
            backgroundColor: round ? (s.colours || palette)
              : s.fill ? ctx => {
                  const area = ctx.chart.chartArea;
                  if (!area) return colour + "22";
                  const g = ctx.chart.ctx.createLinearGradient(0, area.top, 0, area.bottom);
                  g.addColorStop(0, colour + "38"); g.addColorStop(1, colour + "00");
                  return g;
                }
              : colour,
            fill: !!s.fill,
            borderWidth: round ? 2 : 2,
            // A sparse series (a loss logged every few steps) shows its points and joins them across the gaps.
            pointRadius: s.points ? 3 : 0,
            spanGaps: !!s.points,
            pointHoverRadius: 4,
            pointHoverBackgroundColor: colour,
            tension: 0.2,
            borderDash: s.dashed ? [5, 4] : undefined,
            stack: s.stack,
            borderRadius: spec.type === "bar" ? 4 : undefined,
          };
        }),
      },
      options: {
        responsive: true,
        maintainAspectRatio: false,
        cutout: round ? "68%" : undefined,
        animation: window.matchMedia("(prefers-reduced-motion: reduce)").matches ? false : { duration: 450 },
        interaction: { mode: round ? "nearest" : "index", intersect: round },
        // spec.links: one address per label, so a slice or bar opens its own list (the same links are in the page too).
        onClick: spec.links ? (_, items) => { if (items.length) location.href = spec.links[items[0].index + start]; } : undefined,
        onHover: spec.links ? (_, items) => { canvas.style.cursor = items.length ? "pointer" : "default"; } : undefined,
        plugins: {
          legend: { display: !spec.legendOff && (spec.series.length > 1 || round), position: "bottom", labels: { boxWidth: 10, boxHeight: 10, usePointStyle: true, pointStyle: "rectRounded", padding: 14 } },
          tooltip: {
            backgroundColor: css("--ink"), titleColor: surface, bodyColor: surface, padding: 10, cornerRadius: 8, boxPadding: 4,
            callbacks: { label: c => ` ${c.dataset.label || c.label}: ${fmt(c.parsed.y ?? c.parsed)}` },
          },
        },
        scales: round ? {} : {
          x: { stacked: !!spec.stacked, grid: { display: false }, border: { color: grid }, ticks: { maxTicksLimit: 7, autoSkip: true, maxRotation: 0 } },
          y: { stacked: !!spec.stacked, beginAtZero: !!spec.fromZero, grid: { color: grid }, border: { display: false },
               ticks: { maxTicksLimit: 6, callback: v => money ? compact(v) : pct ? `${v}%` : Number(v).toLocaleString("en-IN") } },
        },
      },
    });
    charts.push({ canvas, chart });
  }

  function rebuild(canvas) {
    const i = charts.findIndex(c => c.canvas === canvas);
    if (i >= 0) { charts[i].chart.destroy(); charts.splice(i, 1); }
    build(canvas);
  }

  document.querySelectorAll("canvas[data-chart]").forEach(build);

  // Range buttons for one chart: <div data-chart-ranges="chartId"><button data-range="1Y" aria-pressed="false">…
  document.querySelectorAll("[data-chart-ranges]").forEach(group => {
    group.addEventListener("click", e => {
      const b = e.target.closest("[data-range]");
      if (!b) return;
      const canvas = document.getElementById(group.dataset.chartRanges);
      canvas.dataset.range = b.dataset.range;
      group.querySelectorAll("[data-range]").forEach(x => x.setAttribute("aria-pressed", String(x === b)));
      rebuild(canvas);
    });
  });

  window.addEventListener("aiw:theme", () => [...charts].forEach(c => rebuild(c.canvas)));
  window.addEventListener("aiw:amounts", () => charts.forEach(c => c.chart.update("none")));
  AIW.rebuildChart = rebuild;
})();

// ------------------------------------------------------------------ live SIP calculator
// The page works as a plain form; with JavaScript, every change asks the server (the same C# calculation) again.
(() => {
  const form = document.querySelector("form[data-live-calc]");
  if (!form) return;
  const rupees = v => "₹" + Math.round(Number(v)).toLocaleString("en-IN");
  form.querySelectorAll(".js-hide").forEach(b => b.hidden = true);

  // Each slider mirrors its number box, both ways.
  form.querySelectorAll("input[type=range][data-sync]").forEach(range => {
    const box = document.getElementById(range.dataset.sync);
    range.addEventListener("input", () => { box.value = range.value; box.dispatchEvent(new Event("input", { bubbles: true })); });
    box.addEventListener("input", () => { if (box.value !== "") range.value = box.value; });
  });

  const set = (key, text) => form.ownerDocument.querySelectorAll(`[data-calc="${key}"]`).forEach(el => el.textContent = text);
  const errors = document.querySelector("[data-calc-errors]");
  let timer = 0, seq = 0;

  async function recalc() {
    const mine = ++seq;
    const params = new URLSearchParams(new FormData(form));
    for (const [k, v] of [...params]) if (v === "") params.delete(k);
    let res;
    try { res = await fetch(`${form.dataset.liveCalc}?${params}`, { headers: { Accept: "application/json" } }); } catch { return; }
    if (mine !== seq) return;
    const data = await res.json();
    if (!res.ok) {
      errors.innerHTML = (data.errors || ["Check the inputs."]).map(e => `<div>${escapeHtml(e)}</div>`).join("");
      errors.classList.remove("d-none");
      return;
    }
    errors.classList.add("d-none");
    form.querySelector(".validation-summary-errors")?.classList.add("d-none");
    history.replaceState(null, "", `${form.action}?${params}`);

    const years = form.querySelector("[name=Years]").value;
    set("totalInvested", rupees(data.totalInvested));
    set("gain", rupees(data.gain));
    set("finalValue", rupees(data.finalValue));
    set("years", years); set("years2", years);
    set("monthlyRatePercent", data.monthlyRatePercent);
    set("principalPercent", `${Number(data.principalPercent).toFixed(1)}%`);
    set("growthPercent", `${(100 - Number(data.principalPercent)).toFixed(1)}%`);
    document.querySelectorAll('[data-calc-width="principal"]').forEach(el => el.style.width = `${data.principalPercent}%`);

    const target = document.querySelector("[data-calc-target]");
    if (target) {
      target.classList.toggle("d-none", data.requiredSip == null);
      if (data.requiredSip != null) {
        set("target", rupees(form.querySelector("[name=TargetAmount]").value));
        set("requiredSip", rupees(data.requiredSip));
        set("targetNote", data.targetReachedInYear ? `Your current plan reaches it in year ${data.targetReachedInYear}.` : "Your current plan doesn't reach it within the period.");
      }
    }

    const rows = document.querySelector("[data-calc-rows]");
    if (rows) rows.innerHTML = data.years.map(y =>
      `<tr><td>${y.year}</td><td class="num">${rupees(y.monthlySip)}</td><td class="num">${rupees(y.invested)}</td><td class="num">${rupees(y.value)}</td><td class="num">${rupees(y.gain)}</td></tr>`).join("");

    const canvas = document.getElementById("calcChart");
    if (canvas && AIW.rebuildChart) {
      const spec = JSON.parse(canvas.dataset.chart);
      spec.labels = data.years.map(y => `Year ${y.year}`);
      spec.series[0].data = data.years.map(y => y.invested);
      spec.series[1].data = data.years.map(y => Math.max(0, y.gain));
      canvas.dataset.chart = JSON.stringify(spec);
      AIW.rebuildChart(canvas);
    }
    document.dispatchEvent(new Event("aiw:content"));
  }

  form.addEventListener("input", () => { clearTimeout(timer); timer = setTimeout(recalc, 200); });
  form.addEventListener("submit", e => { e.preventDefault(); recalc(); });
})();

// ------------------------------------------------------------------ admin: "Summarise with AI" (read-only)
(() => {
  document.querySelectorAll("[data-ai-summary]").forEach(button => {
    const target = document.getElementById(button.dataset.target);
    const token = document.querySelector('input[name="__RequestVerificationToken"]')?.value;
    button.addEventListener("click", async () => {
      button.classList.add("is-busy");
      target.innerHTML = '<span class="skeleton line-80"></span><span class="skeleton line-60"></span><span class="visually-hidden">Summarising</span>';
      try {
        const res = await fetch(button.dataset.aiSummary, { method: "POST", headers: { "RequestVerificationToken": token } });
        if (!res.ok) throw new Error(res.status === 429 ? "Too many AI requests. Wait a minute." : "The summary could not be made.");
        const reply = await res.json();
        const lines = reply.text.split("\n").map(l => l.trim()).filter(Boolean)
          .map(l => `<li>${escapeHtml(l.replace(/^[-*•]\s*/, ""))}</li>`).join("");
        const who = reply.source === "local" ? `AI summary by ${escapeHtml(reply.model || "the local model")} on this PC` : "Summary by the rule-based mock mode";
        target.innerHTML = `<ul class="mb-1">${lines}</ul><p class="small text-muted-2 mb-0">${who}. Check it against the record before acting; only an admin can verify or approve.</p>`;
        document.dispatchEvent(new Event("aiw:content"));
      } catch (err) {
        target.innerHTML = `<p class="text-danger small">${escapeHtml(err.message)}</p>`;
      } finally {
        button.classList.remove("is-busy");
      }
    });
  });
})();
