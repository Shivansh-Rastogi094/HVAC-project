// UI Helper Library for HVAC Connect Frontend
// Provides lightweight functions to generate common UI components.
// All functions return HTML strings (or directly manipulate DOM) and are framework‑free.

window.UI = (function () {
  // Mapping of status/type to badge CSS classes
  const statusMap = {
    Open: "badge-primary",
    Assigned: "badge-info",
    "In Progress": "badge-warning",
    Resolved: "badge-success",
    Closed: "badge-secondary",
    "Within SLA": "badge-success",
    "At Risk": "badge-warning",
    Breached: "badge-danger",
  };

  /** Generate a KPI card grid.
   * @param {Array<Array>} items - Each item: [title, value, subtitle, icon]
   */
  function kpis(items) {
    const cards = items
      .map(
        ([title, value, subtitle, icon]) => `
        <div class="kpi-card">
          <div class="kpi-icon">${icon || ""}</div>
          <div class="kpi-value">${value}</div>
          <div class="kpi-title">${title}</div>
          <div class="kpi-subtitle">${subtitle}</div>
        </div>`
      )
      .join("");
    return `<div class="kpi-grid">${cards}</div>`;
  }

  function escapeChartText(value) {
    return String(value).replace(/[&<>"']/g, char => ({
      "&": "&amp;",
      "<": "&lt;",
      ">": "&gt;",
      '"': "&quot;",
      "'": "&#39;"
    })[char]);
  }

  function verticalBarChart(items, options = {}) {
    const width = 560;
    const height = 270;
    const left = 42;
    const right = 18;
    const top = 20;
    const bottom = 52;
    const plotWidth = width - left - right;
    const plotHeight = height - top - bottom;
    const values = items.map(item => Math.max(0, Number(item.value) || 0));
    const maxValue = Math.max(4, Math.ceil(Math.max(0, ...values) / 4) * 4);
    const colors = ["#159a8a", "#5b8def", "#d99a25", "#3b9b6b", "#8393a3"];
    const grid = Array.from({ length: 5 }, (_, index) => {
      const value = maxValue * index / 4;
      const y = top + plotHeight - value / maxValue * plotHeight;
      return `
        <line class="dashboard-chart-gridline" x1="${left}" y1="${y}" x2="${width - right}" y2="${y}"></line>
        <text class="dashboard-chart-axis" x="${left - 10}" y="${y + 4}" text-anchor="end">${value}</text>
      `;
    }).join("");
    const bars = items.map((item, index) => {
      const value = values[index];
      const slotWidth = plotWidth / Math.max(1, items.length);
      const barWidth = Math.min(48, slotWidth * 0.56);
      const x = left + slotWidth * index + (slotWidth - barWidth) / 2;
      const barHeight = value / maxValue * plotHeight;
      const y = top + plotHeight - barHeight;
      const center = x + barWidth / 2;
      const label = escapeChartText(item.label);
      const suffix = options.valueSuffix || "";
      const valueLabel = `${value} ${value === 1 ? suffix.replace(/s$/, "") : suffix}`.trim();
      return `
        <rect x="${x}" y="${y}" width="${barWidth}" height="${barHeight}" rx="5" fill="${item.color || colors[index % colors.length]}">
          <title>${label}: ${valueLabel}</title>
        </rect>
        <text class="dashboard-chart-value" x="${center}" y="${Math.max(top + 12, y - 8)}" text-anchor="middle">${value}</text>
        <text class="dashboard-chart-axis dashboard-chart-category" x="${center}" y="${height - 16}" text-anchor="middle">${label}</text>
      `;
    }).join("");
    const title = escapeChartText(options.title || "Bar chart");
    const ariaLabel = escapeChartText(options.ariaLabel || title);
    const description = items.map((item, index) => {
      const suffix = options.valueSuffix || "";
      return `${escapeChartText(item.label)} ${values[index]} ${values[index] === 1 ? suffix.replace(/s$/, "") : suffix}`.trim();
    }).join(", ");

    return `
      <svg class="dashboard-svg-chart" viewBox="0 0 ${width} ${height}" role="img" aria-label="${ariaLabel}">
        <title>${title}</title>
        <desc>${description}</desc>
        ${grid}
        <line class="dashboard-chart-baseline" x1="${left}" y1="${top + plotHeight}" x2="${width - right}" y2="${top + plotHeight}"></line>
        ${bars}
      </svg>
    `;
  }

  function horizontalBarChart(items, options = {}) {
    const width = 560;
    const left = 190;
    const right = 80;
    const top = 22;
    const rowHeight = 42;
    const bottom = 38;
    const height = Math.max(90, top + items.length * rowHeight + bottom);
    const plotWidth = width - left - right;
    const values = items.map(item => Math.max(0, Number(item.value) || 0));
    const valueSuffix = options.valueSuffix || "";
    const formatValue = value => `${value}${value === 1 ? valueSuffix.replace(/s$/, "") : valueSuffix}`;
    const maxData = Math.max(0, ...values);
    const roughStep = Math.max(1, Math.ceil(maxData / 4));
    const magnitude = Math.pow(10, Math.floor(Math.log10(roughStep)));
    const normalizedStep = roughStep / magnitude;
    const niceStep = (normalizedStep <= 1 ? 1 : normalizedStep <= 2 ? 2 : normalizedStep <= 5 ? 5 : 10) * magnitude;
    const maxValue = options.maxValue || Math.max(niceStep, Math.ceil(maxData / niceStep) * niceStep);
    const tickStep = options.tickStep || niceStep;
    const rows = items.map((item, index) => {
      const value = values[index];
      const progress = Math.min(100, value / maxValue * 100);
      const centerY = top + index * rowHeight + rowHeight / 2;
      const barWidth = Math.round(progress * plotWidth) / 100;
      const label = escapeChartText(item.label);
      const valueLabel = formatValue(value);
      return `
        <text class="dashboard-chart-axis dashboard-horizontal-label" x="${left - 12}" y="${centerY + 4}" text-anchor="end">${label}</text>
        <rect class="dashboard-vendor-track" x="${left}" y="${centerY - 7}" width="${plotWidth}" height="14" rx="7"></rect>
        <rect x="${left}" y="${centerY - 7}" width="${barWidth}" height="14" rx="7" fill="${item.color || "#5b8def"}">
          <title>${label}: ${valueLabel}</title>
        </rect>
        <text class="dashboard-chart-value" x="${width - right + 8}" y="${centerY + 4}">${valueLabel}</text>
      `;
    }).join("");
    const axisY = top + items.length * rowHeight;
    const ticks = [];
    for (let value = 0; value <= maxValue; value += tickStep) {
      const x = left + value / maxValue * plotWidth;
      ticks.push(`
        <line class="dashboard-chart-gridline" x1="${x}" y1="${top - 4}" x2="${x}" y2="${axisY - 2}"></line>
        <text class="dashboard-chart-axis" x="${x}" y="${axisY + 20}" text-anchor="middle">${formatValue(value)}</text>
      `);
    }
    const title = escapeChartText(options.title || "Horizontal bar chart");
    const ariaLabel = escapeChartText(options.ariaLabel || title);
    const description = items.map((item, index) =>
      `${escapeChartText(item.label)} ${formatValue(values[index])}`
    ).join(", ");

    return `
      <svg class="dashboard-svg-chart dashboard-horizontal-chart" viewBox="0 0 ${width} ${height}" role="img" aria-label="${ariaLabel}">
        <title>${title}</title>
        <desc>${description || "No chart data available."}</desc>
        ${ticks.join("")}
        ${rows || `<text class="dashboard-chart-axis" x="${width / 2}" y="${height / 2}" text-anchor="middle">No chart data available</text>`}
      </svg>
    `;
  }

  function table(headings, rows, tableId) {
    const idAttr = tableId ? ` id="${tableId}"` : "";
    const head = headings.map(h => `<th>${h}</th>`).join("");
    const body = rows
      .map(r => `<tr>${r.map(c => `<td>${c}</td>`).join("")}</tr>`)
      .join("");
    return `<table class="ui-table"${idAttr}><thead><tr>${head}</tr></thead><tbody>${body}</tbody></table>`;
  }

  function pagination(pageInfo, paginationId) {
    const startItem = pageInfo.totalItems === 0 ? 0 : pageInfo.startItem;
    return `
      <nav class="pagination" aria-label="Pagination">
        <button class="btn small" type="button" data-pagination-id="${paginationId}" data-pagination-action="prev"
          ${pageInfo.currentPage <= 1 ? "disabled" : ""}>Previous</button>
        <span aria-live="polite">
          Page ${pageInfo.currentPage} of ${pageInfo.totalPages}
          (${startItem}-${pageInfo.endItem} of ${pageInfo.totalItems})
        </span>
        <button class="btn small" type="button" data-pagination-id="${paginationId}" data-pagination-action="next"
          ${pageInfo.currentPage >= pageInfo.totalPages ? "disabled" : ""}>Next</button>
      </nav>`;
  }

  function badge(text, type) {
    const cls = type && statusMap[type] ? statusMap[type] : "badge-default";
    return `<span class="badge ${cls}">${text}</span>`;
  }

  function progress(percent) {
    const safe = Math.min(100, Math.max(0, parseInt(percent, 10) || 0));
    return `<div class="progress-bar"><div class="progress-fill" style="width:${safe}%"></div></div>`;
  }

  function toast(message, duration = 3000) {
    const container = document.getElementById("toastContainer");
    if (!container) return;
    const el = document.createElement("div");
    el.className = "toast";
    el.textContent = message;
    container.appendChild(el);
    setTimeout(() => el.remove(), duration);
  }

  function modal(title, bodyHtml, onClose) {
    const container = document.getElementById("modalContainer");
    if (!container) return;
    container.innerHTML = `
      <div class="modal-overlay"></div>
      <div class="modal">
        <div class="modal-header"><h3>${title}</h3><button class="modal-close" aria-label="Close">&times;</button></div>
        <div class="modal-body">${bodyHtml}</div>
      </div>`;
    container.style.display = "block";
    const closeBtn = container.querySelector('.modal-close');
    closeBtn.addEventListener('click', () => {
      container.style.display = 'none';
      if (onClose) onClose();
    });
  }

  return { kpis, verticalBarChart, horizontalBarChart, table, pagination, badge, progress, toast, modal, statusMap };
})();

