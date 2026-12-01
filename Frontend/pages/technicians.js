/**
 * Page: Technicians & Workers Roster (PB-004, PB-009 / US004)
 */
window.Pages = window.Pages || {};

let technicianPageRows = [];
let technicianPagination = null;
let technicianPaginationReady = false;
function getTechnicianPagination() {
    if (!technicianPagination) {
        technicianPagination = App.createPagination(
            Store.technicians,
            4,
            (paginatedData, pageInfo) => {
                technicianPageRows = paginatedData;
                if (technicianPaginationReady && location.hash.replace(/^#/, "") === "technicians") {
                    Router.loadCurrentPage();
                }
            },
            "technicians",
            {
                searchText: technician => [
                    technician.name,
                    technician.id,
                    technician.vendorName,
                    technician.specialization,
                    technician.activeTickets,
                    technician.phone,
                    technician.status,
                ].join(" "),
                filters: { 2: technician => technician.vendorName },
            }
        );
        technicianPagination.update();
        technicianPaginationReady = true;
    }
    return technicianPagination;
}

window.Pages["technicians"] = function() {

    getTechnicianPagination();
    const rows = technicianPageRows.map(t => [
        `<b>${t.name}</b>`,
        `<code>${t.id}</code>`,
        t.vendorName,
        t.specialization,
        `<span class="badge ${t.activeTickets > 2 ? "amber" : "green"}">
            ${t.activeTickets} jobs
        </span>`,
        t.phone,
        UI.badge(t.status),
        `<button class="btn small" onclick="openTechnicianDetail('${t.id}')">
            View Schedule
        </button>`
    ]);

    return `
        <article class="card">
            <div class="table-tools">
                <input class="filter-input" placeholder="Search technician name, ID, vendor or specialization..." data-filter onkeyup="App.globalSearch()">
                <select class="filter-input" data-column="2" onchange="App.globalSearch()">
                    <option value="">All Vendors</option>
                    ${[...new Set(Store.technicians.map(t => t.vendorName).filter(Boolean))].sort().map(name => `<option value="${name}">${name}</option>`).join("")}
                </select>
                <button class="btn primary" onclick="openCreateTechnicianModal()">+ Add Technician / Worker</button>
                ${canCreateCoordinator() ? `<button class="btn" onclick="openCreateCoordinatorModal()">+ Add Service Coordinator</button>` : ""}
            </div>

            <div class="card-title">
                <div>
                    <h3>Field Service Technicians & Crew Roster</h3>
                    <p>Qualified field technicians, trade certifications, and active dispatch assignments across vendors.</p>
                </div>
            </div>

            ${UI.table(
                [
                    "Technician Name",
                    "Employee ID",
                    "Vendor Affiliation",
                    "Trade Specialization",
                    "Active Workload",
                    "Contact Phone",
                    "Status",
                    "Actions"
                ],
                rows
            )}

            ${UI.pagination(technicianPagination.getPageInfo(), "technicians")}


            <div
                class="list-row"
                style="margin-top:14px;padding-top:10px;">
                <small style="color:#64748b">
                    Showing ${Store.technicians.length} field workers across group
                </small>

                <small style="color:#64748b">
                    Directly assignable through Service Coordinator dispatch desk
                </small>
            </div>
            <div style="margin-top:20px;">
                <div class="card-title">
                    <div><h3>Service Coordinators</h3><p>Dispatch and coordination staff assigned to each vendor.</p></div>
                </div>
                ${UI.table(["Coordinator", "Email", "Vendor", "Phone", "Status"], Store.coordinators.map(c => [
                    `<b>${c.name}</b>`, c.email, c.vendorName, c.phone, UI.badge(c.status)
                ]))}
            </div>
        </article>
    `;
};


  // Technician Detail Modal

async function openTechnicianDetail(technicianId) {
    const tech = Store.technicians.find(t => t.id === technicianId);
    const modal = document.getElementById("modalContainer");
    if (!modal || !tech) return;
    const esc = value => String(value ?? "").replace(/[&<>"']/g, c => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;" }[c]));

    const render = body => {
        modal.innerHTML = `
        <div class="modal-overlay">
            <div class="modal">
                <div class="modal-header">
                    <h2>${esc(tech.name)}</h2>
                    <button class="close-btn" onclick="closeModal()">✕</button>
                </div>
                <div class="modal-body">${body}</div>
                <div class="modal-footer"><button class="btn" onclick="closeModal()">Close</button></div>
            </div>
        </div>`;
        modal.style.display = "flex";
    };

    render(`<p style="color:#64748b">Loading schedule…</p>`);
    try {
        const data = await HvacApi.technicianSchedule(tech.dbId, Auth.getCurrentUser()?.id);
        const t = data.technician;
        const rows = data.jobs.map(j => `
            <tr>
                <td><a href="#" onclick="closeModal(); App.openTicketDetail('${esc(j.ticketNumber)}'); return false;"><b>${esc(j.ticketNumber)}</b></a></td>
                <td>${esc(j.title)}<br><small style="color:#64748b">${esc(j.customerName)} · ${esc(j.locationName)} · ${esc(j.assetTag)}</small></td>
                <td>${UI.badge(j.priority)}</td>
                <td>${UI.badge(({ InProgress: "In Progress" })[j.status] || j.status)}</td>
                <td>${UI.badge(({ WithinSLA: "Within SLA", AtRisk: "At Risk" })[j.slaState] || j.slaState)}<br><small>${j.targetResolutionAt ? esc(new Date(j.targetResolutionAt).toLocaleString()) : "No SLA"}</small></td>
            </tr>`).join("");
        render(`
            <div class="form-grid">
                <div class="form-group"><label>Employee ID</label><p>${esc(t.employeeCode || "N/A")}</p></div>
                <div class="form-group"><label>Vendor</label><p>${esc(t.vendorName || "Independent")}</p></div>
                <div class="form-group"><label>Specialization</label><p>${esc(t.specialisation || "General")}</p></div>
                <div class="form-group"><label>Phone Number</label><p>${esc(t.phoneNumber || "N/A")}</p></div>
                <div class="form-group"><label>Open Jobs</label><p>${data.activeJobs}</p></div>
                <div class="form-group"><label>Availability</label><p>${esc(t.availability)}</p></div>
            </div>
            <hr style="margin:20px 0">
            <h3>Open Jobs (ordered by resolution deadline)</h3>
            ${data.jobs.length ? `<table class="data-table"><thead><tr><th>Ticket</th><th>Job</th><th>Priority</th><th>Status</th><th>SLA / Due</th></tr></thead><tbody>${rows}</tbody></table>`
                : `<p style="color:#64748b">No open jobs assigned to this technician.</p>`}`);
    } catch (error) {
        render(`<p style="color:#ef4444">${esc(error.message || "Could not load schedule.")}</p>`);
    }
}

/* ==================================================
   Close Modal
================================================== */

function closeModal() {

    const modal = document.getElementById("modalContainer");

    if (!modal) return;

    modal.style.display = "none";
    modal.innerHTML = "";
}

//    Create Technician Modal

const escapeVendorName = name => String(name ?? "").replace(/[&<>"]/g, c => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;" }[c]));

// Vendor Admins and Service Coordinators can only add staff to their own vendor, so the vendor is fixed for them.
// Returns that vendor, or null when the user may choose (Super Admin, or staff not linked to a vendor).
function ownVendor() {
    const user = Auth.getCurrentUser();
    if (!user || !["vendoradmin", "coordinator"].includes(user.roleKey) || !user.vendorDbId) return null;
    return Store.vendors.find(v => v.dbId === user.vendorDbId)
        || { id: user.vendorId, dbId: user.vendorDbId, name: user.vendorName || "Your vendor" };
}

function vendorFieldHtml(selectId) {
    const vendor = ownVendor();
    if (vendor) {
        return `<div class="form-group"><label>Vendor</label><p>${escapeVendorName(vendor.name)}</p></div>`;
    }
    return `<div class="form-group"><label>Vendor *</label><select id="${selectId}" required>
            <option value="">Select Vendor</option>
            ${Store.vendors.map(v => `<option value="${escapeVendorName(v.id)}">${escapeVendorName(v.name)}</option>`).join("")}
        </select></div>`;
}

// The vendor id to submit: the user's own vendor when fixed, otherwise the selected option.
function selectedVendorId(selectId) {
    return ownVendor()?.id || document.getElementById(selectId)?.value || "";
}

function openCreateTechnicianModal() {

    const modal = document.getElementById("modalContainer");

    if (!modal) return;

    modal.innerHTML = `
        <div class="modal-overlay">

            <div class="modal">

                <div class="modal-header">
                    <h2>Add Technician / Worker</h2>

                    <button
                        class="close-btn"
                        onclick="closeModal()">
                        ✕
                    </button>
                </div>

                <div class="modal-body">

                    <form id="techForm" onsubmit="saveTechnician(event)">
                    <div class="form-grid">

                        <div class="form-group">
                            <label>Full Name *</label>
                            <input
                                id="techName"
                                type="text"
                                required
                                placeholder="John Smith">
                        </div>

                        <div class="form-group">
                            <label>Email Address *</label>
                            <input
                                id="techEmail"
                                type="email"
                                required
                                maxlength="254"
                                placeholder="john@company.com">
                        </div>

                        <div class="form-group">
                            <label>Phone Number *</label>
                            <input
                                id="techPhone"
                                type="tel"
                                inputmode="numeric"
                                pattern="[0-9]{10}"
                                required
                                oninput="this.value = this.value.replace(/\\D/g, '').slice(0, 10)"
                                placeholder="e.g. 9876543210">
                        </div>

                        <div class="form-group">
                            <label>Password *</label>
                            <input
                                id="techPassword"
                                type="password"
                                minlength="8"
                                required
                                placeholder="Minimum 8 characters">
                        </div>

                        ${vendorFieldHtml("techVendor")}

                        <div class="form-group">
                            <label>Specialization *</label>
                            <select id="techSpecialization" required>
                                <option value="">Select Specialization</option>
                                <option>HVAC / Chillers</option>
                                <option>Refrigeration</option>
                                <option>Electrical</option>
                                <option>Mechanical</option>
                                <option>Controls & Automation</option>
                            </select>
                        </div>

                    </div>
                    </form>

                </div>

                <div class="modal-footer">

                    <button
                        class="btn"
                        onclick="closeModal()">
                        Cancel
                    </button>

                    <button
                        class="btn primary"
                        type="submit"
                        form="techForm">
                        Create Technician
                    </button>

                </div>

            </div>

        </div>
    `;

    modal.style.display = "flex";
}

// Only Super Admins and Vendor Admins may create Service Coordinators (enforced server-side too).
function canCreateCoordinator() {
    return ["superadmin", "vendoradmin"].includes(Auth.getCurrentUser()?.roleKey);
}

function openCreateCoordinatorModal() {
    if (!canCreateCoordinator()) {
        App.showToast("You do not have permission to add service coordinators.", "error");
        return;
    }
    const modal = document.getElementById("modalContainer");
    if (!modal) return;
    modal.innerHTML = `
        <div class="modal-overlay"><div class="modal">
            <div class="modal-header"><h2>Add Service Coordinator</h2><button class="close-btn" onclick="closeModal()">✕</button></div>
            <div class="modal-body">
                <form id="coordinatorForm" onsubmit="saveCoordinator(event)">
                    <div class="form-grid">
                        <div class="form-group"><label>Full Name *</label><input id="coordinatorName" required></div>
                        <div class="form-group"><label>Work Email *</label><input id="coordinatorEmail" type="email" required></div>
                        <div class="form-group"><label>Desk Phone</label><input id="coordinatorPhone" type="tel"></div>
                        <div class="form-group"><label>Initial Password *</label><input id="coordinatorPassword" type="password" minlength="8" required></div>
                        ${vendorFieldHtml("coordinatorVendor")}
                    </div>
                </form>
            </div>
            <div class="modal-footer"><button class="btn" onclick="closeModal()">Cancel</button><button class="btn primary" type="submit" form="coordinatorForm">Create Coordinator</button></div>
        </div></div>`;
    modal.style.display = "flex";
}

async function saveCoordinator(event) {
    event?.preventDefault();
    const form = document.getElementById("coordinatorForm");
    if (!form?.reportValidity()) return;
    try {
        await Store.createCoordinator({
            name: document.getElementById("coordinatorName").value.trim(),
            email: document.getElementById("coordinatorEmail").value.trim(),
            phone: document.getElementById("coordinatorPhone").value.trim(),
            password: document.getElementById("coordinatorPassword").value,
            vendorId: selectedVendorId("coordinatorVendor"),
            vendorDbId: ownVendor()?.dbId
        });
        App.showToast("Service coordinator created successfully.", "success");
        closeModal();
        Router.loadCurrentPage();
    } catch (error) {
        App.showToast(error.message || "Could not create service coordinator.", "error");
    }
}

//   Save Technician

async function saveTechnician(event) {
    if (event) event.preventDefault();

    const form = document.getElementById("techForm");
    if (!form || !form.reportValidity()) return;

    const nameInput = document.getElementById("techName");
    const emailInput = document.getElementById("techEmail");
    const phoneInput = document.getElementById("techPhone");
    const passwordInput = document.getElementById("techPassword");
    const vendorId = selectedVendorId("techVendor");
    const specializationInput = document.getElementById("techSpecialization");
    const name = nameInput.value.trim();
    const email = emailInput.value.trim();
    const phone = phoneInput.value.trim();

    if (!name) {
        App.showToast("Enter the technician's full name.", "error");
        nameInput.focus();
        return;
    }

    if (!emailInput.validity.valid) {
        App.showToast("Enter a valid email address.", "error");
        emailInput.focus();
        return;
    }

    if (!/^\d{10}$/.test(phone)) {
        App.showToast("Enter a valid 10-digit mobile number.", "error");
        phoneInput.focus();
        return;
    }

    if (passwordInput.value.length < 8) {
        App.showToast("Password must be at least 8 characters.", "error");
        passwordInput.focus();
        return;
    }

    if (!vendorId) {
        App.showToast("Select a vendor.", "error");
        document.getElementById("techVendor")?.focus();
        return;
    }

    if (!specializationInput.value) {
        App.showToast("Select a specialization.", "error");
        specializationInput.focus();
        return;
    }

    try {
        await Store.createTechnician({ name, email, phone, password: passwordInput.value,
            vendorId, vendorDbId: ownVendor()?.dbId, specialization: specializationInput.value });
    } catch (error) {
        App.showToast(error.message || "Could not create technician.", "error");
        return;
    }
    App.showToast("Technician created successfully.", "success");
    closeModal();
}
//Expose Functions Globally
window.openTechnicianDetail = openTechnicianDetail;
window.openCreateTechnicianModal = openCreateTechnicianModal;
window.openCreateCoordinatorModal = openCreateCoordinatorModal;
window.saveCoordinator = saveCoordinator;
window.saveTechnician = saveTechnician;
window.closeModal = closeModal;
