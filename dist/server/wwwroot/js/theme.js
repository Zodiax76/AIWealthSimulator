// Loaded in <head>, before the page is drawn, so it never flashes the wrong theme. The CSP allows scripts from this
// site only, so this can't be an inline script. Choices live in this browser only (localStorage); nothing is sent.
(() => {
  const root = document.documentElement;
  const dark = window.matchMedia("(prefers-color-scheme: dark)");
  const read = key => { try { return localStorage.getItem(key); } catch { return null; } };
  const write = (key, value) => { try { value === null ? localStorage.removeItem(key) : localStorage.setItem(key, value); } catch { /* private window */ } };

  // "light" or "dark" when chosen, otherwise follow the computer's setting.
  const choice = () => { const t = read("aiw-theme"); return t === "light" || t === "dark" ? t : "system"; };
  const apply = () => {
    const c = choice();
    root.setAttribute("data-bs-theme", c === "system" ? (dark.matches ? "dark" : "light") : c);
  };
  apply();
  dark.addEventListener("change", () => { if (choice() === "system") { apply(); window.dispatchEvent(new Event("aiw:theme")); } });

  if (read("aiw-hide-amounts") === "1") root.classList.add("hide-amounts");

  // Another tab (or the Arthya demo page) changed a setting: follow it here too, so every open page stays in step.
  window.addEventListener("storage", e => {
    if (e.key === "aiw-theme" || e.key === null) { apply(); window.dispatchEvent(new Event("aiw:theme")); }
    if (e.key === "aiw-hide-amounts" || e.key === null) {
      root.classList.toggle("hide-amounts", read("aiw-hide-amounts") === "1");
      window.dispatchEvent(new Event("aiw:amounts"));
    }
  });

  window.AIW = {
    theme: choice,
    setTheme(value) {
      write("aiw-theme", value === "light" || value === "dark" ? value : null);
      apply();
      window.dispatchEvent(new Event("aiw:theme"));
    },
    amountsHidden: () => root.classList.contains("hide-amounts"),
    setAmountsHidden(hidden) {
      write("aiw-hide-amounts", hidden ? "1" : null);
      root.classList.toggle("hide-amounts", hidden);
      window.dispatchEvent(new Event("aiw:amounts"));
    },
  };
})();
