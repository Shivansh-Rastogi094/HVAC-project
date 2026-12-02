// Core app initialization and navigation for HVAC Connect frontend
// Ties together Auth, Router, UI helpers and the role-based sidebar.

window.App = (function () {
  const paginationControllers = new Map();

  // Sidebar navigation items per role
  const sidebarConfig = {
    "Super Admin": [
      { key: "dashboard",   label: "Dashboard",         },
      { key: "imports",      label: "Import Wizard",    },
      { key: "duplicates",   label: "Duplicate Review", },
      { key: "onboarding",   label: "Onboarding",       },
      { key: "vendors",  label: "Vendors",      },
      { key: "customers",    label: "Customers",        },
      { key: "assets",       label: "Assets",           },
      { key: "technicians",  label: "Technicians",      },
      { key: "tickets",      label: "Tickets",          },
     
    ],
    "Vendor Admin": [
      { key: "vendor-dashboard", label: "Dashboard",   },
      { key: "customers",        label: "Customers",   },
      { key: "assets",           label: "Assets",      },
      { key: "technicians",      label: "Technicians", },
      { key: "tickets",          label: "Tickets",     },
    ],
    "Service Coordinator": [
      { key: "coordinator-dashboard", label: "Dashboard",    },
      { key: "tickets",               label: "Ticket Queue", },
      { key: "technicians",           label: "Technicians",  },
    ],
    "Technician": [
      { key: "technician-dashboard", label: "My Dashboard",  },
      { key: "tickets",              label: "My Tickets",    },
    ],
    "End User": [
      { key: "enduser-dashboard", label: "My Dashboard",},
      { key: "assets",           label: "My Assets", },
      { key: "tickets",           label: "My Tickets", },
      { key: "locations",         label: "My Locations", },
    ],
  };

  // Bootstrap Icons shown beside each sidebar entry
  const navIcons = { "dashboard": "speedometer2", "vendor-dashboard": "speedometer2", "coordinator-dashboard": "speedometer2", "technician-dashboard": "speedometer2", "enduser-dashboard": "speedometer2", "imports": "cloud-arrow-up", "duplicates": "intersect", "onboarding": "clipboard-check", "vendors": "building", "customers": "people", "assets": "cpu", "technicians": "person-gear", "tickets": "ticket-detailed", "locations": "geo-alt" };
  const icon = (name, extraClass = "") => `<i class="bi bi-${name}${extraClass ? " " + extraClass : ""}" aria-hidden="true"></i>`;

  /** Build the sidebar HTML using CSS classes that match main.css */
  function renderSidebar() {
    const user = Auth.getCurrentUser();
    if (!user) return;
    const container = document.getElementById('sidebar');
    if (!container) return;

    const items = sidebarConfig[user.role] || [];
    const currentHash = (location.hash || '').replace('#', '');

     const linksHtml = items.map(item => {
      const isActive = currentHash === item.key ? ' active' : '';
      return `<a href="#${item.key}" class="nav-link${isActive}" data-key="${item.key}">
                ${icon(navIcons[item.key] || "circle")}<span>${item.label}</span>
              </a>`;
    }).join('');

    container.innerHTML = `
      <div class="side-context">
        <small>Workspace</small>
        <strong>${user.workspace || 'HVAC Connect'}</strong>
      </div>
      <nav>${linksHtml}</nav>
    `;

    // Click handler
    container.querySelectorAll('.nav-link').forEach(link => {
      link.addEventListener('click', function (e) {
        e.preventDefault();
        navigate(this.dataset.key);
      });
    });
  }

  function refreshPagination(paginationId, data) {
    const controller = paginationControllers.get(paginationId);
    if (!controller) return false;
    controller.setData(data);
    return true;
  }

  /** Highlight the active sidebar link */
  function updateActiveLink() {
    const hash = (location.hash || '').replace('#', '');
    document.querySelectorAll('#sidebar .nav-link').forEach(link => {
      link.classList.toggle('active', link.dataset.key === hash);
    });
  }

  const refrigerantOptions = ["R-410A", "R-32", "R-22", "R-134a", "R-404A", "R-407C", "R-454B", "R-290 (Propane)",
    "R-744 (CO2)", "R-717 (Ammonia)", "R-1234yf", "N/A (Chilled water / no refrigerant)"];
  let assetFormValidator = null;

  /** Open Add Equipment Modal */
  function openCreateAssetModal() {
    const modal = document.getElementById('modalContainer');
    // End users only see the locations registered to their own company.
    const sites = Store.visibleLocations();
    const escAttr = value => String(value ?? "").replace(/[&<>"]/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;' }[c]));
    const siteOptions = sites.map(site =>
      `<option value="${escAttr(site.id)}">${escAttr(site.name)} · ${escAttr(site.city)} (${escAttr(site.id)})</option>`
    ).join("");
    const isEndUser = Auth.getCurrentUser()?.roleKey === "enduser";
    if (sites.length === 0) {
      showToast(isEndUser ? "Add a location first, then register equipment at it." : "No locations exist yet. Add a location first.", "error");
      return;
    }
    const today = new Date().toISOString().slice(0, 10);

    modal.innerHTML = `
      <div class="modal-overlay">
        <div class="modal large">
          <div class="modal-header">
            <h2>Add Equipment Unit</h2>
            <button class="close-btn" type="button" aria-label="Close" onclick="App.closeModal()"><i class="bi bi-x-lg" aria-hidden="true"></i></button>
          </div>
          <div class="modal-body">
            <form class="form-grid" novalidate onsubmit="return false;">
              <div class="form-group">
                <label for="assetCategory">Category *</label>
                <select id="assetCategory">
                  <option value="">Select category</option>
                  ${["Air Handling Unit", "Rooftop Unit", "Chiller", "Boiler", "Walk-in Cooler", "Refrigeration Rack"].map(name => `<option value="${name}">${name}</option>`).join("")}
                </select>
              </div>
              <div class="form-group">
                <label for="manufacturer">Manufacturer *</label>
                <input type="text" id="manufacturer" maxlength="60" placeholder="e.g. Carrier, Daikin, Blue Star">
              </div>
              <div class="form-group">
                <label for="model">Model *</label>
                <input type="text" id="model" maxlength="40" placeholder="e.g. 39HQ or FXMQ-125PAVE">
              </div>
              <div class="form-group">
                <label for="serial">Serial Number *</label>
                <input type="text" id="serial" maxlength="40" autocomplete="off" placeholder="As printed on the unit, e.g. SN-CR-992144">
              </div>
              <div class="form-group">
                <label for="siteId">${isEndUser ? "Your Location *" : "Location *"}</label>
                <select id="siteId">
                  <option value="">Select location</option>
                  ${siteOptions}
                </select>
              </div>
              <div class="form-group">
                <label for="refrigerant">Refrigerant *</label>
                <select id="refrigerant">
                  <option value="">Select refrigerant</option>
                  ${refrigerantOptions.map(name => `<option value="${name}">${name}</option>`).join("")}
                </select>
              </div>
              <div class="form-group">
                <label for="installDate">Install Date (optional)</label>
                <input type="date" id="installDate" min="1980-01-01" max="${today}">
              </div>
              <div class="form-group">
                <label for="warrantyEnd">Warranty End Date (optional)</label>
                <input type="date" id="warrantyEnd">
              </div>
              <div class="form-group">
                <label for="assetStatus">Status *</label>
                <select id="assetStatus">
                  <option value="">Select status</option>
                  <option value="Active">Active</option>
                  <option value="Inactive">Inactive</option>
                  <option value="Maintenance Due">Maintenance Due</option>
                  <option value="Out Of Service">Out Of Service</option>
                </select>
              </div>
            </form>
          </div>
          <div class="modal-footer">
            <button class="btn" type="button" onclick="App.closeModal()">Cancel</button>
            <button class="btn primary" type="button" id="assetSubmit" disabled onclick="App.saveAsset()">Save Equipment</button>
          </div>
        </div>
      </div>
    `;
    modal.style.display = 'flex';

    // Serial numbers are stored upper-case without spaces.
    document.getElementById('serial').addEventListener('input', event => {
      event.target.value = event.target.value.toUpperCase().replace(/\s+/g, "");
    });

    const { rules, first } = FormValidator;
    const existingSerials = new Set(Store.assets.map(a => (a.serial || "").toUpperCase()).filter(Boolean));
    const pattern = (value, regex, message) => regex.test(value) ? "" : message;

    assetFormValidator = FormValidator.attach({
      assetCategory: { validate: value => rules.required("Category", value) },
      manufacturer: {
        validate: value => first(rules.required("Manufacturer", value), () => rules.length("Manufacturer", value, 2, 60),
          () => pattern(value, /^[A-Za-z0-9][A-Za-z0-9 &.,'()-]*$/, "Manufacturer can contain letters, numbers, spaces and & . , ' ( ) -"),
          () => pattern(value, /[A-Za-z]/, "Manufacturer must include letters."))
      },
      model: {
        validate: value => first(rules.required("Model", value), () => rules.length("Model", value, 2, 40),
          () => pattern(value, /^[A-Za-z0-9][A-Za-z0-9 .\/_-]*$/, "Model can contain letters, numbers, spaces and . / _ -"))
      },
      serial: {
        validate: value => first(rules.required("Serial number", value), () => rules.length("Serial number", value, 4, 40),
          () => pattern(value, /^[A-Z0-9][A-Z0-9\/-]*$/, "Serial number can contain letters, numbers, / and - only."),
          () => pattern(value, /\d/, "Serial number must include at least one digit."),
          () => existingSerials.has(value) ? "A unit with this serial number is already registered." : "")
      },
      siteId: { validate: value => first(rules.required("Location", value),
        () => sites.some(site => site.id === value) ? "" : "Select one of your locations.") },
      refrigerant: { validate: value => rules.required("Refrigerant", value) },
      installDate: {
        validate: value => {
          if (!value) return "";
          const date = new Date(value);
          if (date > new Date()) return "Install date cannot be in the future.";
          if (date < new Date("1980-01-01")) return "Install date must be on or after 1 Jan 1980.";
          return "";
        }
      },
      warrantyEnd: {
        watch: ['installDate'],
        validate: (value, all) => {
          if (!value) return "";
          const date = new Date(value);
          if (all.installDate && date <= new Date(all.installDate)) return "Warranty end date must be after the install date.";
          return "";
        }
      },
      assetStatus: { validate: value => rules.required("Status", value) }
    }, document.getElementById('assetSubmit'));
  }

function createPagination(data, pageSize, renderCallback, paginationId, options) {
  if (!Array.isArray(data)) {
    throw new TypeError("Pagination data must be an array.");
  }
  if (!Number.isInteger(pageSize) || pageSize < 1) {
    throw new RangeError("Pagination page size must be a positive integer.");
  }
  if (typeof renderCallback !== "function") {
    throw new TypeError("Pagination requires a render callback.");
  }
  if (!paginationId || paginationControllers.has(paginationId)) {
    throw new Error("Pagination IDs must be unique and non-empty.");
  }

  const config = options || {};
  let sourceData = data;
  let filteredData = data;
  let currentPage = 1;
  let search = "";
  let filters = {};

  function matches(item) {
    const searchableText = config.searchText
      ? String(config.searchText(item)).toLowerCase()
      : "";
    if (search && !searchableText.includes(search)) return false;

    return Object.keys(filters).every(column => {
      const getValue = config.filters && config.filters[column];
      if (!getValue || !filters[column]) return true;
      return String(getValue(item)).toLowerCase().includes(filters[column]);
    });
  }

  function getPageInfo() {
    const totalItems = filteredData.length;
    const totalPages = Math.max(1, Math.ceil(totalItems / pageSize));
    currentPage = Math.min(currentPage, totalPages);
    const startIndex = (currentPage - 1) * pageSize;
    const endIndex = Math.min(startIndex + pageSize, totalItems);
    return {
      currentPage,
      totalPages,
      totalItems,
      startItem: totalItems ? startIndex + 1 : 0,
      endItem: endIndex,
    };
  }

  function update() {
    filteredData = sourceData.filter(matches);
    const pageInfo = getPageInfo();
    const startIndex = (pageInfo.currentPage - 1) * pageSize;
    renderCallback(filteredData.slice(startIndex, startIndex + pageSize), pageInfo);
    return pageInfo;
  }

  function setFilters(nextSearch, nextFilters) {
    search = String(nextSearch || "").trim().toLowerCase();
    filters = Object.keys(nextFilters || {}).reduce((values, column) => {
      values[column] = String(nextFilters[column] || "").trim().toLowerCase();
      return values;
    }, {});
    currentPage = 1;
    update();
  }

  function setData(nextData) {
    if (!Array.isArray(nextData)) {
      throw new TypeError("Pagination data must be an array.");
    }
    sourceData = nextData;
    currentPage = 1;
    update();
  }

  function next() {
    const pageInfo = getPageInfo();
    if (currentPage < pageInfo.totalPages) {
      currentPage++;
      update();
    }
  }

  function prev() {
    if (currentPage > 1) {
      currentPage--;
      update();
    }
  }

  function reset() {
    currentPage = 1;
    update();
  }

  const controller = { next, prev, reset, update, setData, setFilters, getPageInfo };
  paginationControllers.set(paginationId, controller);
  return controller;
}

function setupPaginationControls() {
  const container = document.getElementById("pageContent");
  if (!container || container.dataset.paginationBound) return;

  container.dataset.paginationBound = "true";
  container.addEventListener("click", event => {
    const button = event.target.closest("[data-pagination-action]");
    if (!button || !container.contains(button)) return;

    const controller = paginationControllers.get(button.dataset.paginationId);
    if (!controller) {
      console.error(`Pagination controller "${button.dataset.paginationId}" was not found.`);
      return;
    }

    if (button.dataset.paginationAction === "next") controller.next();
    else if (button.dataset.paginationAction === "prev") controller.prev();
  });
}


async function saveAsset() {
    if (!assetFormValidator || !assetFormValidator.check()) {
      App.showToast('Please fix the highlighted fields.', 'error');
      return;
    }
    const v = assetFormValidator.values();
    const site = Store.visibleLocations().find(s => s.id === v.siteId);
    const asset = {
      category: v.assetCategory,
      manufacturer: v.manufacturer, model: v.model, serial: v.serial, siteId: v.siteId,
      locationName: site ? site.name : "", refrigerant: v.refrigerant,
      installDate: v.installDate, warrantyEnd: v.warrantyEnd, status: v.assetStatus
    };
    const saveBtn = document.getElementById('assetSubmit');
    if (saveBtn) saveBtn.disabled = true;
    try {
      await Store.createAsset(asset);
    } catch (error) {
      App.showToast(error.message || 'Could not create equipment asset', 'error');
      if (saveBtn) saveBtn.disabled = false;
      return;
    }
    App.showToast('Equipment added successfully', 'success');
    App.closeModal();
    // The asset list picks up the reloaded Store (newest first) on render.
    Router.loadCurrentPage();
}

/** Close Modal */
function closeModal() {

    const modal = document.getElementById('modalContainer');

    if (!modal) return;

    modal.style.display = 'none';
    modal.innerHTML = '';
}


  /** Navigate to a page */
  function navigate(page) {
    // The page renders with an empty search box and filters, so clear any filter left over from a previous visit.
    if (location.hash.replace(/^#/, "") !== page) paginationControllers.get(page)?.setFilters("", {});
    location.hash = page;
    updateActiveLink();
  }

  /** Open a page from the dashboard and pre-apply its search box / filter dropdowns. */
  function openQualityItem(page, preset = {}) {
    navigate(page);
    setTimeout(() => {
      const search = document.querySelector("#pageContent [data-filter]");
      if (search && preset.search) search.value = preset.search;
      Object.entries(preset.filters || {}).forEach(([id, value]) => {
        const select = document.getElementById(id);
        if (select) select.value = value;
      });
      if (preset.search || preset.filters) globalSearch();
    }, 0);
  }

  /** Log out */
  function logout() {
    Auth.logout();
  }

  /** Mobile menu toggle */
  function setupMobileMenu() {
    const toggle = document.getElementById('menuToggle');
    const sidebar = document.getElementById('sidebar');
    if (toggle && sidebar) {
      toggle.addEventListener('click', () => {
        sidebar.classList.toggle('open');
      });
    }
  }

  function showToast(message, type = 'success') {

    const toast = document.createElement('div');

    toast.className = `toast toast-${type}`;
    toast.textContent = message;

    document.body.appendChild(toast);

    setTimeout(() => {
        toast.classList.add('show');
    }, 100);

    setTimeout(() => {
        toast.classList.remove('show');

        setTimeout(() => {
            toast.remove();
        }, 300);
    }, 3000);
}



function openRepairHistory(assetId) {
    const modal = document.getElementById('modalContainer');

    if (!modal) {
        console.error('Modal container not found');
        return;
    }

    // Find the selected asset
    const asset = Store.assets.find(item => item.id === assetId);

    if (!asset) {
        App.showToast('Asset details could not be found', 'error');
        return;
    }

    // Get repair records belonging to the selected asset
    const history = Store.repairHistory
        .filter(item => item.assetId === assetId)
        .sort((a, b) => new Date(b.serviceDate) - new Date(a.serviceDate));

    // Create timeline records
    const historyHtml = history.length
        ? history.map(item => `
            <div class="service-timeline-item">

                <div class="service-timeline-marker"></div>

                <article class="service-history-card">

                    <div class="service-history-top">
                        <div>
                            <span class="service-date">
                                ${item.serviceDate}
                            </span>

                            <h4>
                                ${item.title}
                            </h4>

                            <span class="service-reference">
                                ${item.id} · ${item.ticketId}
                            </span>
                        </div>

                        <span class="service-status service-status-${getStatusClass(item.status)}">
                            ${item.status}
                        </span>
                    </div>

                    <div class="service-meta-grid">

                        <div>
                            <small>Service Type</small>
                            <strong>${item.serviceType}</strong>
                        </div>

                        <div>
                            <small>Priority</small>
                            <strong>${item.priority}</strong>
                        </div>

                        <div>
                            <small>Technician</small>
                            <strong>${item.technicianName}</strong>
                        </div>

                        <div>
                            <small>Service Provider</small>
                            <strong>${item.vendorName}</strong>
                        </div>

                        <div>
                            <small>Labor Hours</small>
                            <strong>${item.laborHours} hours</strong>
                        </div>

                    </div>

                    <div class="service-detail-section">
                        <h5>Findings</h5>
                        <p>${item.findings}</p>
                    </div>

                    <div class="service-detail-section">
                        <h5>Action Taken</h5>
                        <p>${item.actionTaken}</p>
                    </div>

                    ${
                        item.resolutionNotes
                            ? `
                                <div class="service-resolution">
                                    <h5>Resolution</h5>
                                    <p>${item.resolutionNotes}</p>
                                </div>
                              `
                            : ''
                    }

                </article>

            </div>
        `).join('')
        : `
            <div class="empty-service-history">
                <div class="empty-service-icon"><i class="bi bi-tools" aria-hidden="true"></i></div>

                <h3>No service history available</h3>

                <p>
                    No repair or maintenance activity has been
                    recorded for this asset.
                </p>
            </div>
        `;

    // Render modal
    modal.innerHTML = `
        <div class="modal-overlay">

            <div class="modal large service-history-modal">

                <div class="modal-header">

                    <div>
                        <h2>Specifications & Repair History</h2>

                        <p class="modal-subtitle">
                            Complete maintenance timeline for ${asset.id}
                        </p>
                    </div>

                    <button
                        type="button"
                        class="close-btn"
                        aria-label="Close repair history"
                        onclick="App.closeModal()">
                        <i class="bi bi-x-lg" aria-hidden="true"></i>
                    </button>

                </div>

                <div class="modal-body service-history-body">

                    <section class="asset-history-summary">

                        <div class="asset-history-heading">

                            <span class="asset-symbol">
                                ${asset.categoryCode}
                            </span>

                            <div>
                                <h3>
                                    ${asset.manufacturer} ${asset.model}
                                </h3>

                                <p>
                                    ${asset.id} · ${asset.category}
                                </p>
                            </div>

                            <span class="asset-history-status">
                                ${asset.status}
                            </span>

                        </div>

                        <div class="asset-specification-grid">

                            <div>
                                <small>Serial Number</small>
                                <strong>${asset.serial}</strong>
                            </div>

                            <div>
                                <small>Site ID</small>
                                <strong>${asset.siteId}</strong>
                            </div>

                            <div>
                                <small>Location</small>
                                <strong>${asset.locationName}</strong>
                            </div>

                            <div>
                                <small>Refrigerant</small>
                                <strong>${asset.refrigerant}</strong>
                            </div>

                            <div>
                                <small>Install Date</small>
                                <strong>
                                    ${formatServiceDate(asset.installDate)}
                                </strong>
                            </div>

                            <div>
                                <small>Warranty Until</small>
                                <strong>
                                    ${formatServiceDate(asset.warrantyEnd)}
                                </strong>
                            </div>
                            <div>
                                <small>Warranty State</small>
                                <strong>${asset.warrantyState}</strong>
                            </div>

                        </div>

                    </section>

                    <div class="service-history-heading-row">

                        <div>
                            <h3>Service Timeline</h3>

                            <p>
                                ${history.length}
                                ${
                                    history.length === 1
                                        ? 'service record'
                                        : 'service records'
                                }
                            </p>
                        </div>

                    </div>

                    <section class="service-timeline">
                        ${historyHtml}
                    </section>

                </div>

                <div class="modal-footer">

                    <button
                        type="button"
                        class="btn"
                        onclick="App.closeModal()">
                        Close
                    </button>

                </div>

            </div>

        </div>
    `;

    modal.style.display = 'flex';
}


function getStatusClass(status) {
    const normalizedStatus = String(status || '')
        .toLowerCase()
        .replace(/\s+/g, '-');

    const allowedClasses = [
        'resolved',
        'completed',
        'closed',
        'in-progress',
        'open'
    ];

    return allowedClasses.includes(normalizedStatus)
        ? normalizedStatus
        : 'default';
}

function formatServiceDate(dateValue) {
    if (!dateValue) {
        return 'Not available';
    }

    const date = new Date(dateValue);

    if (Number.isNaN(date.getTime())) {
        return dateValue;
    }

    return date.toLocaleDateString('en-US', {
        year: 'numeric',
        month: 'short',
        day: '2-digit'
    });
}

function formatServiceDate(dateValue) {
    if (!dateValue) return 'Not available';

    const date = new Date(dateValue);

    if (Number.isNaN(date.getTime())) {
        return dateValue;
    }

    return date.toLocaleDateString('en-US', {
        year: 'numeric',
        month: 'short',
        day: '2-digit'
    });
}


function openResolveModal(ticketId) {
    const modal = document.getElementById('modalContainer');
    if (!modal) return;


    modal.innerHTML = `
        <div class="modal-overlay">
            <div class="modal large"
                 style="width:600px;max-width:95vw;background:#fff;border-radius:12px;">


                <div class="modal-header"
                     style="display:flex;justify-content:space-between;align-items:center;padding:24px 30px;border-bottom:1px solid #e2e8f0;">
                    <h2 style="margin:0;font-size:32px;font-weight:700;">
                        Submit Resolution
                    </h2>


                    <button class="close-btn"
                            style="background:none;border:none;font-size:24px;cursor:pointer;"
                            onclick="App.closeModal()">
                        <i class="bi bi-x-lg" aria-hidden="true"></i>
                    </button>
                </div>


                <div class="modal-body"
                     style="padding:30px;">


                    <div class="form-group"
                         style="display:flex;flex-direction:column;">
                        <label style="margin-bottom:8px;font-weight:600;color:#334155;">
                            Resolution Remarks <span style="color:red">*</span>
                        </label>


                        <textarea id="resolutionRemarks"
                                  rows="5"
                                  placeholder="Enter resolution details..."
                                  style="width:100%;border:1px solid #cbd5e1;border-radius:8px;padding:12px;resize:vertical;"></textarea>


                        <span id="resolutionError"
                              style="display:none;color:#ef4444;font-size:12px;margin-top:6px;">
                            Resolution Remarks are required.
                        </span>
                    </div>


                </div>


                <div class="modal-footer"
                     style="display:flex;justify-content:flex-end;gap:12px;padding:20px 30px;background:#f8fafc;border-top:1px solid #e2e8f0;">
                    <button class="btn primary"
                            onclick="App.saveResolution('${ticketId}')">
                        Submit
                    </button>


                </div>


            </div>
        </div>
    `;


    modal.style.display = 'flex';


    return modal;
}


async function saveResolution(ticketId) {
  const remarksElement = document.getElementById('resolutionRemarks');
  const errorElement = document.getElementById('resolutionError');


  if (!remarksElement || !errorElement) {
      console.error('Resolution elements not found');
      return;
  }


  const remarks = remarksElement.value.trim();


  // Mandatory validation
  if (remarks.length < 5 || remarks.length > 5000) {
      errorElement.style.display = 'block';
      errorElement.textContent = 'Resolution notes must be between 5 and 5000 characters.';
      remarksElement.style.border = '1px solid #ef4444';
      remarksElement.focus();
      return;
  }


  // Clear error
  errorElement.style.display = 'none';
  remarksElement.style.border = '1px solid #cbd5e1';


  let ticket;
  try {
      ticket = await Store.updateTicketStatus(
          ticketId,
          'Resolved',
          'Technician submitted resolution notes.',
          remarks
      );
  } catch (error) {
      showToast(error.message || 'Could not resolve ticket.', 'error');
      return;
  }

  if (!ticket) {
      showToast('Ticket could not be found.', 'error');
      return;
  }

  closeModal();
  showToast('Resolution submitted successfully.', 'success');
  Router.loadCurrentPage();
}


  /* View Details and Comments Button */ 


  function openTicketDetail(ticketId) {
    // Shows the real ticket (from the API-backed Store) on the ticket-detail page.
    Store.selectedTicketId = ticketId;
    if (location.hash.replace(/^#/, '') === 'ticket-detail') Router.loadCurrentPage();
    else navigate('ticket-detail');
  }
    function globalSearch() {
    const searchInput = document.querySelector("[data-filter]");
    const search = searchInput ? searchInput.value : "";
    const filterValues = Array.from(document.querySelectorAll("[data-column]"))
      .reduce((values, filter) => {
        values[filter.dataset.column] = filter.value;
        return values;
      }, {});
    const paginationButton = document.querySelector(".pagination [data-pagination-id]");
    const controller = paginationButton &&
      paginationControllers.get(paginationButton.dataset.paginationId);

    if (controller) {
      const activeElement = document.activeElement;
      const searchWasFocused = searchInput && activeElement === searchInput;
      const activeColumn = activeElement &&
        document.activeElement.getAttribute("data-column");
      const selectionStart = searchWasFocused
        ? searchInput.selectionStart
        : null;
      controller.setFilters(search, filterValues);

      const refreshedSearch = document.querySelector("[data-filter]");
      if (refreshedSearch) {
        refreshedSearch.value = search;
        if (searchWasFocused) {
          refreshedSearch.focus();
          if (selectionStart !== null) {
            refreshedSearch.setSelectionRange(selectionStart, selectionStart);
          }
        }
      }
      Object.keys(filterValues).forEach(column => {
        const refreshedFilter = Array.from(document.querySelectorAll("[data-column]"))
          .find(filter => filter.dataset.column === column);
        if (refreshedFilter) refreshedFilter.value = filterValues[column];
      });
      if (activeColumn !== null) {
        const refreshedActiveFilter = Array.from(document.querySelectorAll("[data-column]"))
          .find(filter => filter.dataset.column === activeColumn);
        if (refreshedActiveFilter) refreshedActiveFilter.focus();
      }
      return;
    }




    const filters =
        document.querySelectorAll("[data-column]");




    // TABLE PAGES
    const rows =
        document.querySelectorAll("tbody tr");




    if (rows.length > 0) {




        rows.forEach(row => {




            let visible =
                row.textContent.toLowerCase().includes(search);




            filters.forEach(filter => {




                const value =
                    filter.value.toLowerCase();




                if (!value) return;




                const column =
                    parseInt(filter.dataset.column);




                if (
                    !row.cells[column]?.textContent
                        .toLowerCase()
                        .includes(value)
                ) {
                    visible = false;
                }




            });




            row.style.display =
                visible ? "" : "none";




        });




        return;
    }




    // CARD PAGES (Assets, Locations, etc.)
    const cards =
        document.querySelectorAll("[data-card]");




    cards.forEach(card => {




        let visible =
            card.textContent.toLowerCase().includes(search);




        filters.forEach(filter => {




            const value =
                filter.value.toLowerCase();




            if (!value) return;




            const field =
                filter.dataset.column;




            const cardValue =
                (card.dataset[field] || "")
                    .toLowerCase();




            if (!cardValue.includes(value)) {
                visible = false;
            }




        });




        card.style.display =
            visible ? "" : "none";




    });




}


// /Open create ticke model/
  /* ---------- Raise a service ticket (end users and staff, not technicians) ---------- */
  const TICKET_PRIORITIES = [
    { value: "Critical", hint: "Respond within 2h · fix within 4h — safety risk, product loss, site down" },
    { value: "High", hint: "Respond within 4h · fix within 8h — unit failed, no backup" },
    { value: "Medium", hint: "Respond within 8h · fix within 24h — reduced performance" },
    { value: "Low", hint: "Respond within 24h · fix within 48h — minor issue or routine check" }
  ];
  const escTicket = value => String(value ?? "").replace(/[&<>"']/g, c => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;" }[c]));

  function openCreateTicketModal(preselectedAssetId) {
    const modal = document.getElementById("modalContainer");
    if (!modal) return;
    const user = Auth.getCurrentUser();
    if (user?.roleKey === "technician") { showToast("Technicians cannot raise tickets.", "error"); return; }

    const assets = Store.visibleAssets().filter(a => a.status === "Active");
    const siteIds = new Set(assets.map(a => a.siteId));
    const sites = Store.visibleLocations().filter(s => siteIds.has(s.id));
    if (assets.length === 0) {
      showToast(user?.roleKey === "enduser"
        ? "Register active equipment at one of your locations before raising a ticket."
        : "No active equipment is registered yet.", "error");
      return;
    }
    const preselected = assets.find(a => a.id === preselectedAssetId);
    const startSite = preselected?.siteId || (sites.length === 1 ? sites[0].id : "");

    modal.innerHTML = `
      <div class="modal-overlay">
        <div class="modal large">
          <div class="modal-header">
            <h2>Raise a Service Ticket</h2>
            <button class="close-btn" type="button" aria-label="Close" onclick="App.closeModal()"><i class="bi bi-x-lg" aria-hidden="true"></i></button>
          </div>
          <div class="modal-body">
            <p style="font-size:13px;color:#64748b;margin-bottom:14px">Tell us which unit has a problem. A service coordinator will pick it up and send a technician.</p>
            <div class="form-grid">
              <div class="form-group">
                <label for="ticketSite">Location *</label>
                <select id="ticketSite">
                  <option value="">Select location</option>
                  ${sites.map(s => `<option value="${escTicket(s.id)}" ${s.id === startSite ? "selected" : ""}>${escTicket(s.name)} · ${escTicket(s.city)}</option>`).join("")}
                </select>
                <small class="field-error" id="ticketSiteError" style="color:#ef4444;display:none"></small>
              </div>
              <div class="form-group">
                <label for="ticketAsset">Equipment *</label>
                <select id="ticketAsset"></select>
                <small class="field-error" id="ticketAssetError" style="color:#ef4444;display:none"></small>
              </div>
              <div class="form-group">
                <label for="ticketPriority">Priority *</label>
                <select id="ticketPriority">
                  ${TICKET_PRIORITIES.map(p => `<option value="${p.value}" ${p.value === "Medium" ? "selected" : ""}>${p.value}</option>`).join("")}
                </select>
                <small id="ticketPriorityHint" style="color:#64748b"></small>
              </div>
              <div class="form-group">
                <label for="ticketTitle">Issue Title *</label>
                <input id="ticketTitle" type="text" maxlength="200" placeholder="e.g. Walk-in cooler not holding temperature">
                <small class="field-error" id="ticketTitleError" style="color:#ef4444;display:none"></small>
              </div>
            </div>
            <div class="form-group" style="margin-top:12px">
              <label for="ticketDescription">What is happening? *</label>
              <textarea id="ticketDescription" rows="4" maxlength="2000" placeholder="Symptoms, alarms or error codes, when it started, anything you already tried"></textarea>
              <small style="color:#64748b"><span id="ticketDescriptionCount">0</span>/2000</small>
              <small class="field-error" id="ticketDescriptionError" style="color:#ef4444;display:none"></small>
            </div>
          </div>
          <div class="modal-footer">
            <button class="btn" onclick="App.closeModal()">Cancel</button>
            <button class="btn primary" id="ticketSubmitBtn" onclick="App.saveTicket()">Submit Ticket</button>
          </div>
        </div>
      </div>`;
    modal.style.display = "flex";

    const siteSelect = document.getElementById("ticketSite");
    const assetSelect = document.getElementById("ticketAsset");
    const fillAssets = () => {
      const list = assets.filter(a => a.siteId === siteSelect.value);
      assetSelect.innerHTML = siteSelect.value
        ? `<option value="">Select equipment</option>` + list.map(a =>
            `<option value="${escTicket(a.id)}" ${a.id === preselected?.id ? "selected" : ""}>${escTicket(a.id)} · ${escTicket(a.category)} · ${escTicket(a.manufacturer)} ${escTicket(a.model)}</option>`).join("")
        : `<option value="">Select a location first</option>`;
      assetSelect.disabled = !siteSelect.value;
    };
    const priority = document.getElementById("ticketPriority");
    const showHint = () => { document.getElementById("ticketPriorityHint").textContent = TICKET_PRIORITIES.find(p => p.value === priority.value)?.hint || ""; };
    const description = document.getElementById("ticketDescription");
    siteSelect.addEventListener("change", fillAssets);
    priority.addEventListener("change", showHint);
    description.addEventListener("input", () => { document.getElementById("ticketDescriptionCount").textContent = description.value.length; });
    fillAssets();
    showHint();
  }

  async function saveTicket() {
    const value = id => (document.getElementById(id)?.value || "").trim();
    const setError = (id, message) => {
      const el = document.getElementById(id + "Error");
      if (el) { el.textContent = message || ""; el.style.display = message ? "block" : "none"; }
      return !message;
    };
    const title = value("ticketTitle"), description = value("ticketDescription");
    const valid = [
      setError("ticketSite", value("ticketSite") ? "" : "Select the location."),
      setError("ticketAsset", value("ticketAsset") ? "" : "Select the equipment that needs service."),
      setError("ticketTitle", title.length >= 3 ? "" : "Enter a short title (at least 3 characters)."),
      setError("ticketDescription", description.length >= 5 ? "" : "Describe the problem (at least 5 characters).")
    ].every(Boolean);
    if (!valid) return;

    const button = document.getElementById("ticketSubmitBtn");
    if (button) { button.disabled = true; button.textContent = "Submitting…"; }
    let created;
    try {
      created = await Store.createTicket({ assetId: value("ticketAsset"), title, description, priority: value("ticketPriority") });
    } catch (error) {
      showToast(error.message || "Could not create ticket.", "error");
      if (button) { button.disabled = false; button.textContent = "Submit Ticket"; }
      return;
    }
    closeModal();
    showToast(`Ticket ${created.ticketNumber} raised. A coordinator will assign a technician.`, "success");
    openTicketDetail(created.ticketNumber);
  }
  /** Give every table cell a data-label from its column header so tables can stack into cards on
   *  narrow screens instead of scrolling sideways (see .table-stack in css/ux-standards.css). */
  function labelTables(root) {
    root.querySelectorAll('table').forEach(table => {
      const headers = Array.from(table.querySelectorAll('thead th')).map(th => th.textContent.trim());
      if (!headers.length) return;
      table.classList.add('table-stack');
      table.querySelectorAll('tbody tr').forEach(row => {
        let column = 0;
        Array.from(row.cells).forEach(cell => {
          if (!cell.hasAttribute('data-label')) cell.setAttribute('data-label', headers[column] || '');
          column += cell.colSpan || 1;
        });
      });
    });
  }

  /** Stack a table into cards only when its columns cannot fit the space available. */
  function fitTables(root) {
    root.querySelectorAll('table.table-stack').forEach(table => {
      const container = table.parentElement;
      if (!container) return;
      table.classList.remove('is-stacked');
      if (table.scrollWidth > container.clientWidth + 1) table.classList.add('is-stacked');
    });
  }

  function watchTables() {
    const content = document.getElementById('pageContent');
    if (!content) return;
    const refresh = () => { labelTables(content); fitTables(content); };
    refresh();
    let pending = false;
    const schedule = () => {
      if (pending) return;
      pending = true;
      requestAnimationFrame(() => { pending = false; refresh(); });
    };
    new MutationObserver(schedule).observe(content, { childList: true, subtree: true });
    window.addEventListener('resize', schedule);
  }

  /** Init */
  async function init() {
    const user = await Auth.refreshSession();
    if (!user) {
      window.location.replace('index.html');
      return;
    }

    try {
      Store.currentUser = user;
      await Store.loadFromApi();
    } catch (error) {
      const content = document.getElementById('pageContent');
      if (content) content.innerHTML = `<div class="card" style="padding:24px"><h2>Could not load HVAC Connect data</h2><p>${String(error.message || error).replace(/[&<>"']/g, c => ({'&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;',"'":'&#39;'}[c]))}</p><p>Check that the API is running and reachable at ${HvacApi.baseUrl}.</p></div>`;
      return;
    }

    // Header
    const nameEl = document.getElementById('currentUserName');
    const roleEl = document.getElementById('currentUserRole');
    const avatarEl = document.getElementById('userAvatar');
    if (nameEl) nameEl.textContent = user.fullName || user.name || '';
    if (roleEl) roleEl.textContent = user.role || '';
    if (avatarEl) avatarEl.textContent = user.avatar || (user.name || 'U').slice(0, 2).toUpperCase();

    // Logout
    const logoutBtn = document.getElementById('logoutBtn');
    if (logoutBtn) logoutBtn.addEventListener('click', logout);

    // Mobile menu
    setupMobileMenu();

    // Responsive tables
    watchTables();

    // Sidebar
    renderSidebar();

    // Default hash
    if (!location.hash) {
      const defaultPage = Auth.getDefaultLandingPage(user);
      location.hash = '#' + defaultPage;
    }

    // Listen for hash changes to update active link
    window.addEventListener('hashchange', updateActiveLink);

    // Load page
    setupPaginationControls();
    Router.loadCurrentPage();
  }
  async function handleSaveStatusUpdate(ticketId) {
    const status = document.getElementById("updateStatusSelect")?.value;
    const message = document.getElementById("updateStatusMsg")?.value.trim() || "";
    try {
      await Store.updateTicketStatus(ticketId, status, message);
      showToast("Ticket status updated.", "success");
      Router.loadCurrentPage();
    } catch (error) {
      showToast(error.message || "Could not update ticket.", "error");
    }
  }

  async function startTicketWork(ticketId) {
    try {
      await Store.updateTicketStatus(ticketId, "In Progress", "Technician started work.");
      showToast("Status updated to In Progress.", "success");
      Router.loadCurrentPage();
    } catch (error) {
      showToast(error.message || "Could not start ticket work.", "error");
    }
  }

  async function handleAddComment(ticketId) {
    const text = document.getElementById("newCommentText")?.value.trim();
    const internal = Boolean(document.getElementById("commentInternalCheck")?.checked);
    const commentType = document.getElementById("commentTypeSelect")?.value || "UserComment";
    if (!text) { showToast("Enter a comment before posting.", "error"); return; }
    try {
      await Store.addTicketComment(ticketId, text, internal, commentType);
      await Store.loadFromApi();
      Router.loadCurrentPage();
    } catch (error) {
      showToast(error.message || "Could not post comment.", "error");
    }
  }

  async function setTechnicianAvailability(technicianId, availability) {
    try {
      await Store.updateTechnicianAvailability(technicianId, availability);
      showToast(`Availability changed to ${availability === "OffDuty" ? "Off Duty" : "Available"}.`, "success");
    } catch (error) {
      showToast(error.message || "Could not change availability.", "error");
    }
    Router.loadCurrentPage();
  }

  function openAssetDetail(assetId) {


    const asset = Store.assets.find(a => a.id === assetId);


    if (!asset) {
        alert("Asset not found");
        return;
    }


    Store.selectedAsset = asset;


    navigate("asset-detail");
}
return {
    init,
    navigate,
    logout,
    openCreateAssetModal,
    saveAsset,
    openQualityItem,
    openRepairHistory,
    closeModal,
    showToast,
    toast: showToast,
    saveResolution,
    handleSaveStatusUpdate,
    startTicketWork,
    handleAddComment,
    setTechnicianAvailability,
    openResolveModal,
    openTicketDetail,
    openAssetDetail,
    openCreateTicketModal,
    globalSearch,
    refreshPagination,
    saveTicket,
    createPagination,
};

})();
