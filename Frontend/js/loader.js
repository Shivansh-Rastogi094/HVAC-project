/* Global activity indicator for HVAC Connect.
 * Every API call made through HvacApi.request is tracked here, so any user action that hits the
 * backend shows a top progress bar plus a spinner overlay with a 0-100% progress readout.
 * - Several requests started together (e.g. the dashboard data load) advance the percentage as each completes.
 * - File uploads report real byte progress via Loader.setUploadProgress.
 * Pages can also wrap their own async work: Loader.track(promise, "Saving…").
 */
window.Loader = (function () {
  const SHOW_DELAY_MS = 0;     // show on every API action, even fast ones, so users always get feedback
  const MIN_VISIBLE_MS = 350;  // once shown, stay long enough to be noticed rather than flicker

  let active = 0;        // requests currently in flight
  let started = 0;       // requests started in the current burst
  let finished = 0;      // requests finished in the current burst
  let uploadFraction = null;
  let trickle = 0;       // simulated progress for a single request with no byte info
  let label = "Loading…";
  let shownAt = 0;
  let showTimer = null;
  let hideTimer = null;
  let trickleTimer = null;
  let root = null;

  function ensureDom() {
    if (root) return root;
    root = document.createElement("div");
    root.className = "global-loader";
    root.setAttribute("aria-hidden", "true");
    root.innerHTML = `
      <div class="global-loader-bar"><div class="global-loader-bar-fill"></div></div>
      <div class="global-loader-overlay">
        <div class="global-loader-card" role="status" aria-live="polite">
          <div class="global-loader-spinner" aria-hidden="true"></div>
          <div class="global-loader-text">
            <span class="global-loader-label">Loading…</span>
            <span class="global-loader-percent">0%</span>
          </div>
          <div class="global-loader-track"><div class="global-loader-track-fill"></div></div>
        </div>
      </div>`;
    document.body.appendChild(root);
    return root;
  }

  function percent() {
    if (uploadFraction !== null) return Math.round(uploadFraction * 95);
    if (started === 0) return 0;
    // Completed requests drive the bulk; the trickle fills the gap for the request(s) still running.
    const base = finished / started;
    const pending = (started - finished) / started;
    return Math.min(95, Math.round((base + pending * trickle) * 100));
  }

  function render() {
    if (!root) return;
    const value = active === 0 ? 100 : percent();
    root.querySelector(".global-loader-bar-fill").style.width = value + "%";
    root.querySelector(".global-loader-track-fill").style.width = value + "%";
    root.querySelector(".global-loader-percent").textContent = value + "%";
    root.querySelector(".global-loader-label").textContent = label;
  }

  function show() {
    showTimer = null;
    ensureDom();
    shownAt = Date.now();
    root.classList.add("is-active");
    root.setAttribute("aria-hidden", "false");
    document.body.setAttribute("aria-busy", "true");
    render();
  }

  function hide() {
    hideTimer = null;
    if (!root) return;
    root.classList.remove("is-active");
    root.setAttribute("aria-hidden", "true");
    document.body.removeAttribute("aria-busy");
  }

  function begin(text) {
    if (text) label = text;
    if (active === 0) {
      started = 0;
      finished = 0;
      trickle = 0;
      uploadFraction = null;
      clearTimeout(hideTimer);
      hideTimer = null;
      // Still visible from the previous burst: keep it up rather than restarting the delay.
      if (!(root && root.classList.contains("is-active")) && !showTimer) {
        if (SHOW_DELAY_MS > 0) showTimer = setTimeout(show, SHOW_DELAY_MS);
        else if (document.body) show();
      }
      clearInterval(trickleTimer);
      trickleTimer = setInterval(() => { trickle += (0.9 - trickle) * 0.08; render(); }, 200);
    }
    active += 1;
    started += 1;
    render();
  }

  function end() {
    if (active === 0) return;
    active -= 1;
    finished += 1;
    trickle = 0;
    render();
    if (active > 0) return;
    clearInterval(trickleTimer);
    trickleTimer = null;
    label = "Loading…";
    if (showTimer) { clearTimeout(showTimer); showTimer = null; return; }
    const wait = Math.max(0, MIN_VISIBLE_MS - (Date.now() - shownAt));
    hideTimer = setTimeout(hide, wait + 150); // let the bar reach 100% before fading
  }

  function setUploadProgress(loaded, total) {
    if (!total) return;
    uploadFraction = Math.max(0, Math.min(1, loaded / total));
    render();
  }

  async function track(promise, text) {
    begin(text);
    try { return await promise; } finally { end(); }
  }

  return { begin, end, track, setUploadProgress, isBusy: () => active > 0 };
})();
