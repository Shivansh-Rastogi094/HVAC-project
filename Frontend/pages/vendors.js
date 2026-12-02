/**
 * Page: Vendor Management Directory (PB-017, PB-018 / US016, US017)
 */
window.Pages = window.Pages || {};

function escapeVendorHtml(value) {
    return String(value == null ? "" : value).replace(/[&<>"']/g, character => ({
        "&": "&amp;",
        "<": "&lt;",
        ">": "&gt;",
        '"': "&quot;",
        "'": "&#39;"
    })[character]);
}

let vendorPageRows = [];
let vendorPagination = null;
let vendorPaginationReady = false;
function getVendorPagination() {
    if (!vendorPagination) {
        vendorPagination = App.createPagination(
            Store.vendors,
            4,
            (paginatedData, pageInfo) => {
                vendorPageRows = paginatedData;
                if (vendorPaginationReady && location.hash.replace(/^#/, "") === "vendors") {
                    Router.loadCurrentPage();
                }
            },
            "vendors",
            {
                searchText: vendor => [
                    vendor.name,
                    vendor.id,
                    vendor.region,
                    vendor.sitesCount,
                    vendor.phase,
                    vendor.status,
                ].join(" "),
                filters: { 6: vendor => vendor.status },
            }
        );
        vendorPagination.update();
        vendorPaginationReady = true;
    }
    return vendorPagination;
}


window.Pages["vendors"] = function() {
    getVendorPagination();
    const isSuperAdmin = Auth.getCurrentUser()?.roleKey === "superadmin";
    const rows =  vendorPageRows.map(c => [
        `<b>${escapeVendorHtml(c.name)}</b>`,
        `<code>${escapeVendorHtml(c.id)}</code>`,
        escapeVendorHtml(c.region),
        `${escapeVendorHtml(c.sitesCount)} sites`,
        escapeVendorHtml(c.phase),
        UI.progress(escapeVendorHtml(c.progress)),
        UI.badge(c.status),
        ...(isSuperAdmin ? [`<button class="btn small" onclick="openAddVendorAdminModal('${escapeVendorHtml(c.id)}')">+ Admin Login</button>`] : []),
    ]);

    return `
        <article class="card">
            <div class="table-tools">
                <input class="filter-input" placeholder="Search vendor name, code or region..." data-filter  onkeyup="App.globalSearch()">
                    <select class="filter-input" data-column="6" id="vendorStatusFilter" onchange="App.globalSearch()">
                    <option value="">All</option>
                    <option value="Active">Active</option>
                    <option value="Pending Onboarding">Pending Onboarding</option>
                    <option value="Inactive">Inactive</option>
                </select>
                <button class="btn primary" onclick="openCreateVendorModal()">+ Register New Vendor</button>
            </div>

            <div class="card-title">
                <div>
                    <h3>Acquired HVAC Vendor Organizations</h3>
                    <p>Centralized directory of all roll-up companies and operating brands.</p>
                </div>
            </div>

            ${UI.table(["Vendor Name", "Code", "Territory Region", "Serviced Locations", "Onboarding Phase", "Readiness", "Status", ...(isSuperAdmin ? ["Actions"] : [])], rows)}

            ${UI.pagination(vendorPagination.getPageInfo(), "vendors")}
            
            <div class="list-row" style="margin-top: 14px; padding-top: 10px;">
                <small style="color:#64748b">Showing ${Store.vendors.length} registered vendors across group portfolio</small>
                <small style="color:#64748b">Phase 1: Coexist & Import · Phase 2: Controlled Cutover</small>
            </div>
        </article>
    `;
};

// Aliases for navigation
window.Pages["vendors"] = window.Pages["vendors"];

function openCreateVendorModal() {
    const modal = document.getElementById("modalContainer");
    if (!modal) {
        console.error("Vendor registration modal container not found.");
        return;
    }

    modal.innerHTML = `
        <div class="modal-overlay">
            <div class="modal">
                <div class="modal-header">
                    <h2>Register New Vendor</h2>
                    <button class="close-btn" onclick="App.closeModal()"><i class="bi bi-x-lg" aria-hidden="true"></i></button>
                </div>
                <div class="modal-body">
                    <div class="form-grid">
                        <div class="form-group">
                            <label for="vendorName">Vendor Name*</label>
                            <input id="vendorName" type="text" required maxlength="120">
                        </div>
                        <div class="form-group">
                            <label for="vendorRegion">Territory Region*</label>
                            <input id="vendorRegion" type="text" required maxlength="80">
                        </div>
                        <div class="form-group">
                            <label for="vendorContact">Primary Contact Person Name*</label>
                            <input id="vendorContact" type="text" maxlength="100">
                        </div>
                        <div class="form-group">
                            <label for="vendorEmail">Contact Email*</label>
                            <input id="vendorEmail" type="email" maxlength="254" required>
                        </div>
                        <div class="form-group"><label for="vendorPhone">Contact Phone*</label><input id="vendorPhone" type="tel" required></div>
                        <div class="form-group">
                            <label for="vendorSites">Serviced Locations</label>
                            <input id="vendorSites" type="number" min="0" step="1" value="0">
                        </div>
                        <div class="form-group"><label for="vendorAdminFirst">Admin First Name*</label><input id="vendorAdminFirst" required></div>
                        <div class="form-group"><label for="vendorAdminLast">Admin Last Name*</label><input id="vendorAdminLast" required></div>
                        <div class="form-group"><label for="vendorAdminEmail">Admin Login Email*</label><input id="vendorAdminEmail" type="email" required></div>
                        <div class="form-group"><label for="vendorAdminPassword">Initial Password*</label><input id="vendorAdminPassword" type="password" minlength="8" required></div>
                    </div>
                </div>
                <div class="modal-footer">
                    <button class="btn" onclick="App.closeModal()">Cancel</button>
                    <button class="btn primary" onclick="saveNewVendor()">Register Vendor</button>
                </div>
            </div>
        </div>
    `;
    modal.style.display = "flex";
}

async function saveNewVendor() {
    const name = document.getElementById("vendorName").value.trim();
    const region = document.getElementById("vendorRegion").value.trim();
    const contactName = document.getElementById("vendorContact").value.trim();
    const emailInput = document.getElementById("vendorEmail");
    const contactEmail = emailInput.value.trim();
    const contactPhone = document.getElementById("vendorPhone").value.trim();
    const sitesInput = document.getElementById("vendorSites");
    const sitesCount = Number(sitesInput.value);
    const adminFirstName = document.getElementById("vendorAdminFirst").value.trim();
    const adminLastName = document.getElementById("vendorAdminLast").value.trim();
    const adminEmail = document.getElementById("vendorAdminEmail").value.trim();
    const adminPassword = document.getElementById("vendorAdminPassword").value;

    if (!name || !region || !Number.isInteger(sitesCount) || sitesCount < 0 ||
        !emailInput.checkValidity() || !contactPhone) {
        App.showToast("Enter vendor and contact details, admin credentials, and a valid location count.", "error");
        return;
    }

    const contact = [contactName, contactEmail].filter(Boolean).join(" · ") || "Not provided";
    try {
        await Store.createVendor({ name, region, contactName, contactEmail, contactPhone, adminFirstName, adminLastName, adminEmail, adminPassword });
    } catch (error) {
        App.showToast(error.message || "Could not register vendor.", "error");
        return;
    }

    App.closeModal();
    App.showToast("Vendor registered successfully.", "success");
    if (!App.refreshPagination("vendors", Store.vendors)) Router.loadCurrentPage();
}

function openAddVendorAdminModal(vendorCode) {
    const vendor = Store.vendors.find(v => v.id === vendorCode);
    const modal = document.getElementById("modalContainer");
    if (!modal || !vendor) return;
    modal.innerHTML = `
        <div class="modal-overlay">
            <div class="modal">
                <div class="modal-header">
                    <h2>Add Vendor Admin · ${escapeVendorHtml(vendor.name)}</h2>
                    <button class="close-btn" onclick="App.closeModal()"><i class="bi bi-x-lg" aria-hidden="true"></i></button>
                </div>
                <div class="modal-body">
                    <div class="form-grid">
                        <div class="form-group"><label for="extraAdminFirst">First Name*</label><input id="extraAdminFirst" required></div>
                        <div class="form-group"><label for="extraAdminLast">Last Name*</label><input id="extraAdminLast" required></div>
                        <div class="form-group"><label for="extraAdminEmail">Login Email*</label><input id="extraAdminEmail" type="email" required></div>
                        <div class="form-group"><label for="extraAdminPassword">Initial Password*</label><input id="extraAdminPassword" type="password" minlength="8" required>
                            <small style="color:#64748b">At least 8 characters with upper, lower, digit and special character.</small></div>
                    </div>
                </div>
                <div class="modal-footer">
                    <button class="btn" onclick="App.closeModal()">Cancel</button>
                    <button class="btn primary" onclick="saveVendorAdmin('${escapeVendorHtml(vendor.id)}')">Create Admin Login</button>
                </div>
            </div>
        </div>`;
    modal.style.display = "flex";
}

async function saveVendorAdmin(vendorCode) {
    const vendor = Store.vendors.find(v => v.id === vendorCode);
    if (!vendor) return;
    const payload = {
        actingUserId: Auth.getCurrentUser()?.id,
        firstName: document.getElementById("extraAdminFirst").value.trim(),
        lastName: document.getElementById("extraAdminLast").value.trim(),
        email: document.getElementById("extraAdminEmail").value.trim(),
        password: document.getElementById("extraAdminPassword").value
    };
    try {
        await HvacApi.createVendorAdmin(vendor.dbId, payload);
    } catch (error) {
        App.showToast(error.message || "Could not create vendor admin.", "error");
        return;
    }
    App.closeModal();
    App.showToast(`Vendor Admin login created for ${vendor.name}.`, "success");
}

window.openCreateVendorModal = openCreateVendorModal;
window.saveNewVendor = saveNewVendor;
window.openAddVendorAdminModal = openAddVendorAdminModal;
window.saveVendorAdmin = saveVendorAdmin;
