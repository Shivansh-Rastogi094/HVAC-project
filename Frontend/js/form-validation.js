/* Shared form helpers: live field validation with a gated submit button, Indian address rules
 * (state list, 6-digit PIN with India Post zone check and optional online lookup) and a
 * Google-Maps-style weekly opening-hours picker. */

/* ===== Live validation ===== */
window.FormValidator = (function () {
  /**
   * @param {Object<string, {validate: Function, asyncValidate?: Function, read?: Function, watch?: string[]}>} fields
   *   keyed by element id. validate(value, values) returns an error message or "".
   *   asyncValidate(value, values) runs after validate passes and resolves to an error message or "".
   *   read() overrides how the value is read; watch lists extra element ids whose changes re-run this field.
   * @param {HTMLButtonElement} submitButton stays disabled until every field is valid.
   */
  function attach(fields, submitButton) {
    const state = {};
    const asyncResults = {};
    const asyncTokens = {};

    const read = id => fields[id].read ? fields[id].read() : (document.getElementById(id)?.value || "").trim();
    const values = () => Object.fromEntries(Object.keys(fields).map(id => [id, read(id)]));

    function errorElement(id) {
      let el = document.getElementById(id + "-error");
      if (!el) {
        const input = document.getElementById(id);
        if (!input) return null;
        el = document.createElement("small");
        el.id = id + "-error";
        el.className = "field-error";
        el.setAttribute("role", "alert");
        (input.closest(".form-group") || input.parentElement).appendChild(el);
        input.setAttribute("aria-describedby", el.id);
      }
      return el;
    }

    function show(id) {
      const input = document.getElementById(id);
      const el = errorElement(id);
      const message = state[id].touched ? state[id].error : "";
      if (el) {
        el.textContent = message === "pending" ? "Checking…" : message;
        el.classList.toggle("is-pending", message === "pending");
      }
      if (input) {
        input.classList.toggle("is-invalid", Boolean(message) && message !== "pending");
        input.classList.toggle("is-valid", state[id].touched && !state[id].error);
        input.setAttribute("aria-invalid", message && message !== "pending" ? "true" : "false");
      }
    }

    function validateField(id) {
      const all = values();
      let error = fields[id].validate(all[id], all) || "";
      if (!error && fields[id].asyncValidate) {
        const key = all[id];
        if (asyncResults[id] && asyncResults[id].key === key) error = asyncResults[id].error;
        else {
          error = "pending";
          const token = (asyncTokens[id] || 0) + 1;
          asyncTokens[id] = token;
          Promise.resolve(fields[id].asyncValidate(key, all)).catch(() => "").then(result => {
            if (asyncTokens[id] !== token) return;
            asyncResults[id] = { key, error: result || "" };
            validateField(id);
            refreshButton();
          });
        }
      }
      state[id].error = error;
      show(id);
    }

    function refreshButton() {
      const ok = Object.keys(fields).every(id => !state[id].error);
      if (submitButton) {
        submitButton.disabled = !ok;
        submitButton.title = ok ? "" : "Complete all required fields correctly to continue";
      }
      return ok;
    }

    function revalidate(id, touch) {
      if (touch) state[id].touched = true;
      validateField(id);
      // Fields that depend on this one (e.g. PIN depends on state) re-check too.
      Object.keys(fields).forEach(other => {
        if (other !== id && (fields[other].watch || []).includes(id)) validateField(other);
      });
      refreshButton();
    }

    Object.keys(fields).forEach(id => {
      state[id] = { touched: false, error: "" };
      const targets = [id, ...(fields[id].listen || [])];
      targets.forEach(targetId => {
        const el = document.getElementById(targetId);
        if (!el) return;
        el.addEventListener("input", () => revalidate(id, true));
        el.addEventListener("change", () => revalidate(id, true));
        el.addEventListener("blur", () => revalidate(id, true), true);
      });
    });
    Object.keys(fields).forEach(validateField);
    refreshButton();

    return {
      /** Validate everything, reveal all errors, and report whether the form can be submitted. */
      check() {
        Object.keys(fields).forEach(id => { state[id].touched = true; validateField(id); });
        const ok = refreshButton();
        if (!ok) {
          const first = Object.keys(fields).find(id => state[id].error && state[id].error !== "pending");
          document.getElementById(first)?.focus();
        }
        return ok;
      },
      values,
      revalidate: id => revalidate(id, false)
    };
  }

  // Reusable rules
  const rules = {
    required: (label, value) => value ? "" : `${label} is required.`,
    length: (label, value, min, max) => value.length < min ? `${label} must be at least ${min} characters.`
      : value.length > max ? `${label} must be at most ${max} characters.` : "",
    personName: (label, value) => /^[A-Za-z][A-Za-z .'-]*$/.test(value) ? "" : `${label} can contain only letters, spaces, apostrophes, dots and hyphens.`,
    indianMobile: value => /^[6-9]\d{9}$/.test(value.replace(/^(\+91|91|0)[\s-]?/, "").replace(/[\s-]/g, ""))
      ? "" : "Enter a valid 10-digit Indian mobile number starting with 6, 7, 8 or 9."
  };

  /** Run rule functions in order and return the first error. */
  function first(...checks) {
    for (const check of checks) {
      const message = typeof check === "function" ? check() : check;
      if (message) return message;
    }
    return "";
  }

  return { attach, rules, first };
})();

/* ===== Indian address rules ===== */
window.IndiaAddress = (function () {
  // India Post assigns the first PIN digit by postal zone; each state/UT falls in one or more zones.
  const states = {
    "Andaman and Nicobar Islands": [7], "Andhra Pradesh": [5], "Arunachal Pradesh": [7], "Assam": [7], "Bihar": [8],
    "Chandigarh": [1], "Chhattisgarh": [4], "Dadra and Nagar Haveli and Daman and Diu": [3], "Delhi": [1], "Goa": [4],
    "Gujarat": [3], "Haryana": [1], "Himachal Pradesh": [1], "Jammu and Kashmir": [1], "Jharkhand": [8], "Karnataka": [5],
    "Kerala": [6], "Ladakh": [1], "Lakshadweep": [6], "Madhya Pradesh": [4], "Maharashtra": [4], "Manipur": [7],
    "Meghalaya": [7], "Mizoram": [7], "Nagaland": [7], "Odisha": [7], "Puducherry": [6], "Punjab": [1], "Rajasthan": [3],
    "Sikkim": [7], "Tamil Nadu": [6], "Telangana": [5], "Tripura": [7], "Uttar Pradesh": [2], "Uttarakhand": [2], "West Bengal": [7]
  };
  const stateNames = Object.keys(states);

  function stateOptions(selected) {
    return `<option value="">Select state / UT</option>` + stateNames.map(name =>
      `<option value="${name}" ${name === selected ? "selected" : ""}>${name}</option>`).join("");
  }

  /** Format and zone check that needs no network access. */
  function validatePin(pin, state) {
    if (!pin) return "PIN code is required.";
    if (!/^\d+$/.test(pin)) return "PIN code can contain digits only.";
    if (pin.length !== 6) return "PIN code must be exactly 6 digits.";
    if (pin[0] === "0") return "PIN code cannot start with 0.";
    if (pin[0] === "9") return "PIN codes starting with 9 are reserved for Army Post Offices.";
    if (state && states[state] && !states[state].includes(Number(pin[0])))
      return `A PIN code in ${state} starts with ${states[state].join(" or ")}.`;
    return "";
  }

  // Online check against India Post data (public postalpincode.in service). If the service cannot be
  // reached the format/zone check above still applies, so the form never gets stuck on a network error.
  const cache = new Map();
  async function lookupPin(pin) {
    if (cache.has(pin)) return cache.get(pin);
    const controller = new AbortController();
    const timer = setTimeout(() => controller.abort(), 4000);
    try {
      const response = await fetch(`https://api.postalpincode.in/pincode/${encodeURIComponent(pin)}`, { signal: controller.signal });
      if (!response.ok) return null;
      const [result] = await response.json();
      const offices = result?.Status === "Success" ? result.PostOffice || [] : [];
      const info = result?.Status === "Success" || result?.Status === "Error"
        ? { found: offices.length > 0, state: offices[0]?.State || "", district: offices[0]?.District || "" } : null;
      if (info) cache.set(pin, info);
      return info;
    } catch (error) {
      return null;
    } finally {
      clearTimeout(timer);
    }
  }

  const normalise = name => String(name || "").toLowerCase().replace(/[^a-z]/g, "");
  const sameState = (a, b) => normalise(a) === normalise(b) ||
    (normalise(a).includes("delhi") && normalise(b).includes("delhi")) ||
    (normalise(a).includes("dadra") && normalise(b).includes("daman"));

  return { states, stateNames, stateOptions, validatePin, lookupPin, sameState };
})();

/* ===== Weekly opening hours picker ===== */
window.HoursPicker = (function () {
  const days = [["Mon", "Monday"], ["Tue", "Tuesday"], ["Wed", "Wednesday"], ["Thu", "Thursday"], ["Fri", "Friday"], ["Sat", "Saturday"], ["Sun", "Sunday"]];

  function render(prefix) {
    const rows = days.map(([short, long], index) => {
      const weekday = index < 5;
      return `
        <div class="hours-row" data-day="${short}">
          <span class="hours-day">${long}</span>
          <label class="hours-toggle"><input type="checkbox" id="${prefix}-${short}-open" ${weekday ? "checked" : ""}> <span>${weekday ? "Open" : "Closed"}</span></label>
          <div class="hours-times">
            <input type="time" id="${prefix}-${short}-from" value="09:00" aria-label="${long} opening time" step="900">
            <span class="hours-sep">to</span>
            <input type="time" id="${prefix}-${short}-to" value="18:00" aria-label="${long} closing time" step="900">
            <label class="hours-24"><input type="checkbox" id="${prefix}-${short}-24"> 24 hours</label>
          </div>
        </div>`;
    }).join("");
    return `
      <div class="hours-picker" id="${prefix}">
        <div class="hours-presets">
          <button type="button" class="btn small" data-hours-preset="weekdays">Mon–Fri, 9–6</button>
          <button type="button" class="btn small" data-hours-preset="mon-sat">Mon–Sat, 9–6</button>
          <button type="button" class="btn small" data-hours-preset="always">Open 24/7</button>
          <button type="button" class="btn small" data-hours-preset="copy">Copy Monday to all open days</button>
        </div>
        ${rows}
      </div>`;
  }

  function sync(prefix) {
    days.forEach(([short]) => {
      const open = document.getElementById(`${prefix}-${short}-open`);
      const allDay = document.getElementById(`${prefix}-${short}-24`);
      const row = open.closest(".hours-row");
      row.classList.toggle("is-closed", !open.checked);
      row.querySelector(".hours-toggle span").textContent = open.checked ? "Open" : "Closed";
      [`${prefix}-${short}-from`, `${prefix}-${short}-to`].forEach(id => { document.getElementById(id).disabled = !open.checked || allDay.checked; });
      allDay.disabled = !open.checked;
    });
  }

  function setDay(prefix, short, open, from, to, allDay) {
    document.getElementById(`${prefix}-${short}-open`).checked = open;
    if (from) document.getElementById(`${prefix}-${short}-from`).value = from;
    if (to) document.getElementById(`${prefix}-${short}-to`).value = to;
    document.getElementById(`${prefix}-${short}-24`).checked = Boolean(allDay);
  }

  function bind(prefix, onChange) {
    const root = document.getElementById(prefix);
    root.addEventListener("input", () => { sync(prefix); onChange?.(); });
    root.addEventListener("change", () => { sync(prefix); onChange?.(); });
    root.querySelectorAll("[data-hours-preset]").forEach(button => button.addEventListener("click", () => {
      const preset = button.dataset.hoursPreset;
      if (preset === "copy") {
        const [from, to, allDay] = ["from", "to", "24"].map(part => document.getElementById(`${prefix}-Mon-${part}`));
        days.slice(1).forEach(([short]) => {
          if (document.getElementById(`${prefix}-${short}-open`).checked) setDay(prefix, short, true, from.value, to.value, allDay.checked);
        });
      } else {
        days.forEach(([short], index) => {
          const open = preset === "always" || index < (preset === "mon-sat" ? 6 : 5);
          setDay(prefix, short, open, "09:00", "18:00", preset === "always");
        });
      }
      sync(prefix);
      onChange?.();
    }));
    sync(prefix);
  }

  function readDays(prefix) {
    return days.map(([short, long]) => ({
      short, long,
      open: document.getElementById(`${prefix}-${short}-open`).checked,
      allDay: document.getElementById(`${prefix}-${short}-24`).checked,
      from: document.getElementById(`${prefix}-${short}-from`).value,
      to: document.getElementById(`${prefix}-${short}-to`).value
    }));
  }

  function validate(prefix) {
    const list = readDays(prefix);
    if (!list.some(day => day.open)) return "Select at least one open day.";
    for (const day of list) {
      if (!day.open || day.allDay) continue;
      if (!day.from || !day.to) return `Enter opening and closing times for ${day.long}.`;
      if (day.to <= day.from) return `${day.long}: closing time must be after opening time.`;
    }
    return "";
  }

  const format12 = time => {
    const [h, m] = time.split(":").map(Number);
    return `${((h + 11) % 12) + 1}:${String(m).padStart(2, "0")} ${h < 12 ? "AM" : "PM"}`;
  };

  /** Summarise as text, grouping consecutive days with the same hours: "Mon–Fri 9:00 AM–6:00 PM; Sat–Sun Closed". */
  function toText(prefix) {
    const list = readDays(prefix).map(day => ({ ...day,
      label: !day.open ? "Closed" : day.allDay ? "Open 24 hours" : `${format12(day.from)}–${format12(day.to)}` }));
    const groups = [];
    list.forEach(day => {
      const last = groups[groups.length - 1];
      if (last && last.label === day.label) last.end = day.short;
      else groups.push({ start: day.short, end: day.short, label: day.label });
    });
    return groups.map(g => `${g.start === g.end ? g.start : `${g.start}–${g.end}`} ${g.label}`).join("; ");
  }

  return { render, bind, validate, toText };
})();
