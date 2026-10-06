// AI co-pilot panel. Talks to /AI/Insights and /AI/Ask with the antiforgery token in a header.
(() => {
  const root = document.getElementById("copilot");
  if (!root) return;

  const log = document.getElementById("copilotLog");
  const input = document.getElementById("copilotInput");
  const token = root.querySelector('input[name="__RequestVerificationToken"]').value;
  const history = [];
  let busy = false;

  const escape = s => s.replace(/[&<>"']/g, c => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;" }[c]));

  // Minimal Markdown: paragraphs, "- " bullets and **bold**. Everything is escaped first.
  function render(text) {
    const inline = t => t.replace(/\*\*(.+?)\*\*/g, "<strong>$1</strong>");
    let html = "", inList = false;
    for (const raw of escape(text).split("\n")) {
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
    el.innerHTML = `<span class="who">${role === "user" ? "You" : "Assistant"}</span><div class="tool-calls"></div><div class="body">${html}</div>`;
    log.appendChild(el);
    log.scrollTop = log.scrollHeight;
    return el;
  }

  function showReply(el, reply) {
    const calls = el.querySelector(".tool-calls");
    for (const c of reply.toolCalls || []) {
      let summary = "";
      try {
        const out = JSON.parse(c.output);
        summary = out.error ? `error: ${out.error}`
          : out.probability_percent !== undefined ? `${out.probability_percent}% chance`
          : out.impact !== undefined ? `impact ₹${Math.round(out.impact).toLocaleString("en-IN")}`
          : "portfolio loaded";
      } catch { summary = "done"; }
      const d = document.createElement("details");
      d.className = "tool-call";
      d.innerHTML = `<summary><code>${escape(c.name)}</code> → ${escape(summary)}</summary><pre>${escape(c.input)}\n\n${escape(c.output)}</pre>`;
      calls.appendChild(d);
    }
    const unverified = reply.unverifiedFigures || [];
    const warning = unverified.length
      ? `<p class="small unverified">Check these figures. They didn't come from a simulator calculation: ${unverified.map(escape).join(", ")}</p>`
      : "";
    const meta = reply.source === "local"
      ? `<p class="small text-muted-2">Answered on this PC by ${escape(reply.model || "AIWealth Advisor")} · ${(reply.toolCalls || []).length} simulator call(s)</p>`
      : "";
    el.querySelector(".body").innerHTML = render(reply.text) + warning + meta;
    log.scrollTop = log.scrollHeight;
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
    root.querySelectorAll("button, textarea").forEach(b => b.disabled = true);
    if (label) addMessage("user", escape(label));
    const reply = addMessage("ai", '<span class="thinking">Working</span>');
    try {
      const data = await call(url, body);
      showReply(reply, data);
      if (body?.question) {
        history.push({ role: "user", text: body.question }, { role: "assistant", text: data.text });
      }
    } catch (e) {
      reply.querySelector(".body").innerHTML = `<p>${escape(e.message)}</p>`;
    } finally {
      busy = false;
      root.querySelectorAll("button, textarea").forEach(b => b.disabled = false);
    }
  }

  const ask = question => run(question, root.dataset.askUrl, { question, history: history.slice(-12) });

  root.querySelector("[data-copilot-insights]").addEventListener("click", () =>
    run("Review my portfolio", root.dataset.insightsUrl));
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
})();

// Small page behaviours. The pages work without JavaScript; this only makes them friendlier.
(() => {
  const escape = s => String(s).replace(/[&<>"']/g, c => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;" }[c]));

  // Ask before destructive actions: <button data-confirm="Remove this nominee?">.
  document.addEventListener("click", e => {
    const el = e.target.closest("[data-confirm]");
    if (el && !window.confirm(el.dataset.confirm)) e.preventDefault();
  });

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

  // Charts: <canvas data-chart='{"type":"line","labels":[...],"series":[{"label":"NAV","data":[...]}]}'>.
  const colours = ["#0b6e69", "#2a78d6", "#eb6834", "#1baf7a", "#eda100", "#e87ba4", "#9aa5a0"];
  const rupees = v => "₹" + Number(v).toLocaleString("en-IN", { maximumFractionDigits: 0 });
  document.querySelectorAll("canvas[data-chart]").forEach(canvas => {
    if (!window.Chart) return;
    const spec = JSON.parse(canvas.dataset.chart);
    const money = spec.money === true;
    const round = spec.type === "doughnut" || spec.type === "pie";
    new window.Chart(canvas, {
      type: spec.type,
      data: {
        labels: spec.labels,
        datasets: spec.series.map((s, i) => ({
          label: s.label,
          data: s.data,
          borderColor: round ? "#fff" : (s.colour || colours[i % colours.length]),
          backgroundColor: round ? (s.colours || colours) : (s.fill ? (s.colour || colours[i]) + "22" : (s.colour || colours[i % colours.length])),
          fill: !!s.fill,
          borderWidth: round ? 2 : 2,
          pointRadius: 0,
          pointHoverRadius: 4,
          tension: 0.15,
          borderDash: s.dashed ? [5, 4] : undefined,
        })),
      },
      options: {
        responsive: true,
        maintainAspectRatio: false,
        animation: window.matchMedia("(prefers-reduced-motion: reduce)").matches ? false : { duration: 400 },
        interaction: { mode: "index", intersect: false },
        plugins: {
          legend: { display: spec.series.length > 1 || round, position: "bottom", labels: { boxWidth: 12 } },
          tooltip: { callbacks: { label: c => `${c.dataset.label || c.label}: ${money ? rupees(c.parsed.y ?? c.parsed) : (c.parsed.y ?? c.parsed).toLocaleString("en-IN")}` } },
        },
        scales: round ? {} : {
          x: { grid: { display: false }, ticks: { maxTicksLimit: 8, autoSkip: true } },
          y: { beginAtZero: !!spec.fromZero, ticks: { callback: v => money ? rupees(v) : v.toLocaleString("en-IN") } },
        },
      },
    });
  });

  // Admin: "Summarise with AI". The summary is read-only; the admin still decides everything.
  document.querySelectorAll("[data-ai-summary]").forEach(button => {
    const target = document.getElementById(button.dataset.target);
    const token = document.querySelector('input[name="__RequestVerificationToken"]')?.value;
    button.addEventListener("click", async () => {
      button.classList.add("is-busy");
      target.innerHTML = '<p class="thinking text-muted-2">Summarising</p>';
      try {
        const res = await fetch(button.dataset.aiSummary, { method: "POST", headers: { "RequestVerificationToken": token } });
        if (!res.ok) throw new Error(res.status === 429 ? "Too many AI requests. Wait a minute." : "The summary could not be made.");
        const reply = await res.json();
        const lines = reply.text.split("\n").map(l => l.trim()).filter(Boolean)
          .map(l => `<li>${escape(l.replace(/^[-*•]\s*/, ""))}</li>`).join("");
        const who = reply.source === "local" ? `AI summary by ${escape(reply.model || "the local model")} on this PC` : "Summary by the rule-based mock mode";
        target.innerHTML = `<ul class="mb-1">${lines}</ul><p class="small text-muted-2 mb-0">${who}. Check it against the record before acting; only an admin can verify or approve.</p>`;
      } catch (err) {
        target.innerHTML = `<p class="text-danger small">${escape(err.message)}</p>`;
      } finally {
        button.classList.remove("is-busy");
      }
    });
  });
})();
