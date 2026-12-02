/**
 * Page: Technicians & Workers Roster (PB-004, PB-009 / US004)
 */
window.Pages = window.Pages || {};

let technicianPageRows = [];
let technicianPagination = null;
let technicianPaginationReady = false;
let technicianPaginationSource = null;
function getTechnicianPagination() {
    if (technicianPagination && technicianPaginationSource !== Store.technicians) {
        technicianPaginationSource = Store.technicians;
        technicianPaginationReady = false;
        technicianPagination.setData(Store.technicians);
        technicianPaginationReady = true;
    }
    if (!technicianPagination) {
        technicianPaginationSource = Store.technicians;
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

// Service coordinators get their own paginated list under the technician roster.
const COORDINATOR_PAGE_SIZE = 5;
let coordinatorPageRows = [];
let coordinatorPagination = null;
let coordinatorPaginationReady = false;
let coordinatorPaginationSource = null;
function getCoordinatorPagination() {
    if (coordinatorPagination && coordinatorPaginationSource !== Store.coordinators) {
        // Store reloaded (e.g. a coordinator was just added): show the fresh list.
        coordinatorPaginationSource = Store.coordinators;
        coordinatorPaginationReady = false;
        coordinatorPagination.setData(Store.coordinators);
        coordinatorPaginationReady = true;
    }
    if (!coordinatorPagination) {
        coordinatorPaginationSource = Store.coordinators;
        coordinatorPagination = App.createPagination(
            Store.coordinators,
            COORDINATOR_PAGE_SIZE,
            paginatedData => {
                coordinatorPageRows = paginatedData;
                if (coordinatorPaginationReady && location.hash.replace(/^#/, "") === "technicians") {
                    Router.loadCurrentPage();
                }
            },
            "coordinators"
        );
        coordinatorPagination.update();
        coordinatorPaginationReady = true;
    }
    return coordinatorPagination;
}

window.Pages["technicians"] = function() {
    const canViewCoordinatorRoster = ["superadmin", "vendoradmin"].includes(Auth.getCurrentUser()?.roleKey);
    const canManageAvailability = ["superadmin", "vendoradmin"].includes(Auth.getCurrentUser()?.roleKey);
    if (canViewCoordinatorRoster) getCoordinatorPagination();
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
        UI.badge(t.availability),
        canManageAvailability ? `<select aria-label="Availability for ${t.name}" onchange="App.setTechnicianAvailability(${t.dbId}, this.value)">
            <option value="Available" ${t.availability === "Available" ? "selected" : ""}>Available</option>
            <option value="OffDuty" ${t.availability === "Off Duty" ? "selected" : ""}>Off Duty</option>
            ${t.availability === "On Job" ? `<option value="OnJob" selected>On Job</option>` : ""}
        </select>` : "",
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
                    "Availability",
                    ...(canManageAvailability ? ["Manage Availability"] : []),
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
            ${canViewCoordinatorRoster ? `<div style="margin-top:20px;">
                <div class="card-title">
                    <div><h3>Service Coordinators</h3><p>Dispatch and coordination staff assigned to each vendor.</p></div>
                </div>
                ${UI.table(["Coordinator", "Email", "Vendor", "Phone", "Status"], coordinatorPageRows.map(c => [
                    `<b>${c.name}</b>`, c.email, c.vendorName, c.phone, UI.badge(c.status)
                ]))}
                ${Store.coordinators.length === 0 ? `<p style="color:#64748b;margin-top:10px">No service coordinators yet.</p>` : ""}
                ${UI.pagination(coordinatorPagination.getPageInfo(), "coordinators")}
            </div>` : ""}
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
                    <button class="close-btn" onclick="closeModal()"><i class="bi bi-x-lg" aria-hidden="true"></i></button>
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
let technicianFormValidator = null;

function staffNameError(label, value) {
    if (!value) return `${label} is required.`;
    if (value.length < 2 || value.length > 75) return `${label} must be between 2 and 75 characters.`;
    if (!/^[\p{L}][\p{L} .'-]*$/u.test(value))
        return `${label} can contain letters, spaces, apostrophes, hyphens, and periods only.`;
    return "";
}

function staffEmailError(value) {
    return value && value.length <= 254 && /^[^\s@]+@[^\s@]+\.[^\s@]+$/.test(value)
        ? "" : "Enter a valid email address.";
}

function staffPasswordError(value) {
    return value.length >= 8 && /\p{Lu}/u.test(value) && /\p{Ll}/u.test(value) &&
        /\p{Nd}/u.test(value) && /[^\p{L}\p{N}]/u.test(value)
        ? "" : "Password must be at least 8 characters and include uppercase, lowercase, digit, and special character.";
}

function filterInputCharacters(id, allowedCharacters) {
    const input = document.getElementById(id);
    input.addEventListener("input", () => {
        const previousValue = input.value;
        const caret = input.selectionStart;
        const nextValue = previousValue.replace(allowedCharacters, "");
        if (nextValue === previousValue) return;

        const removedBeforeCaret = previousValue.slice(0, caret).length -
            previousValue.slice(0, caret).replace(allowedCharacters, "").length;
        input.value = nextValue;
        input.setSelectionRange(caret - removedBeforeCaret, caret - removedBeforeCaret);
    }, true);
}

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
                        <i class="bi bi-x-lg" aria-hidden="true"></i>
                    </button>
                </div>

                <div class="modal-body">

                    <form id="techForm" novalidate onsubmit="saveTechnician(event)">
                    <div class="form-grid">

                        <div class="form-group">
                            <label for="techFirstName">First Name *</label>
                            <input
                                id="techFirstName"
                                type="text"
                                maxlength="75"
                                autocomplete="given-name"
                                required
                                placeholder="John">
                        </div>

                        <div class="form-group">
                            <label for="techLastName">Last Name *</label>
                            <input
                                id="techLastName"
                                type="text"
                                maxlength="75"
                                autocomplete="family-name"
                                required
                                placeholder="Smith">
                        </div>

                        <div class="form-group">
                            <label for="techEmail">Email Address *</label>
                            <input
                                id="techEmail"
                                type="email"
                                required
                                maxlength="254"
                                autocomplete="email"
                                placeholder="john@company.com">
                        </div>

                        <div class="form-group">
                            <label for="techPhone">Phone Number *</label>
                            <input
                                id="techPhone"
                                type="tel"
                                inputmode="numeric"
                                pattern="[0-9]{10}"
                                maxlength="10"
                                required
                                placeholder="e.g. 9876543210">
                        </div>

                        <div class="form-group">
                            <label for="techPassword">Password *</label>
                            <input
                                id="techPassword"
                                type="password"
                                autocomplete="new-password"
                                required
                                placeholder="Minimum 8 characters">
                        </div>

                        ${vendorFieldHtml("techVendor")}

                        <div class="form-group">
                            <label for="techSpecialization">Specialization *</label>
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
                        id="techSubmitButton"
                        type="submit"
                        form="techForm">
                        Create Technician
                    </button>

                </div>

            </div>

        </div>
    `;

    modal.style.display = "flex";
    const fields = {
        techFirstName: { validate: value => staffNameError("First name", value) },
        techLastName: { validate: value => staffNameError("Last name", value) },
        techEmail: { validate: staffEmailError },
        techPhone: {
            validate: value => /^[6-9][0-9]{9}$/.test(value)
                ? "" : "Enter a valid 10-digit mobile number starting with 6, 7, 8 or 9."
        },
        techPassword: {
            read: () => document.getElementById("techPassword")?.value || "",
            validate: staffPasswordError
        },
        techSpecialization: {
            validate: value => value ? "" : "Select a specialization."
        }
    };
    if (!ownVendor()) {
        fields.techVendor = {
            validate: value => value ? "" : "Select an active vendor."
        };
    }
    filterInputCharacters("techFirstName", /[^\p{L} .'-]/gu);
    filterInputCharacters("techLastName", /[^\p{L} .'-]/gu);
    filterInputCharacters("techPhone", /[^0-9]/g);
    technicianFormValidator = FormValidator.attach(fields, document.getElementById("techSubmitButton"));
}

// Only Super Admins and Vendor Admins may create Service Coordinators (enforced server-side too).
let coordinatorFormValidator = null;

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
            <div class="modal-header"><h2>Add Service Coordinator</h2><button class="close-btn" onclick="closeModal()"><i class="bi bi-x-lg" aria-hidden="true"></i></button></div>
            <div class="modal-body">
                <form id="coordinatorForm" novalidate onsubmit="saveCoordinator(event)">
                    <div class="form-grid">
                        <div class="form-group"><label for="coordinatorFirstName">First Name *</label><input id="coordinatorFirstName" type="text" maxlength="75" autocomplete="given-name" required></div>
                        <div class="form-group"><label for="coordinatorLastName">Last Name *</label><input id="coordinatorLastName" type="text" maxlength="75" autocomplete="family-name" required></div>
                        <div class="form-group"><label for="coordinatorEmail">Work Email *</label><input id="coordinatorEmail" type="email" maxlength="254" autocomplete="email" required></div>
                        <div class="form-group"><label for="coordinatorPhone">Desk Phone</label><input id="coordinatorPhone" type="tel" autocomplete="tel"></div>
                        <div class="form-group">
                            <label for="coordinatorPassword">Initial Password *</label>
                            <input id="coordinatorPassword" type="password" autocomplete="new-password" required>
                        </div>
                        ${vendorFieldHtml("coordinatorVendor")}
                    </div>
                </form>
            </div>
            <div class="modal-footer"><button class="btn" onclick="closeModal()">Cancel</button><button class="btn primary" id="coordinatorSubmitButton" type="submit" form="coordinatorForm">Create Coordinator</button></div>
        </div></div>`;
    modal.style.display = "flex";

    const fields = {
        coordinatorFirstName: { validate: value => staffNameError("First name", value) },
        coordinatorLastName: { validate: value => staffNameError("Last name", value) },
        coordinatorEmail: { validate: staffEmailError },
        coordinatorPhone: {
            validate: value => !value || /^\+?(?:\([0-9]{3}\)|[0-9]{3})[ .-]?[0-9]{3}[ .-]?[0-9]{4}$/.test(value)
                ? "" : "Enter a 10-digit phone number, for example 555-123-4567 or (555) 123-4567."
        },
        coordinatorPassword: {
            read: () => document.getElementById("coordinatorPassword")?.value || "",
            validate: staffPasswordError
        }
    };
    if (!ownVendor()) {
        fields.coordinatorVendor = {
            validate: value => value ? "" : "Select an active vendor."
        };
    }

    filterInputCharacters("coordinatorFirstName", /[^\p{L} .'-]/gu);
    filterInputCharacters("coordinatorLastName", /[^\p{L} .'-]/gu);
    filterInputCharacters("coordinatorPhone", /[^0-9+(). -]/g);
    coordinatorFormValidator = FormValidator.attach(fields, document.getElementById("coordinatorSubmitButton"));
}

async function saveCoordinator(event) {
    event?.preventDefault();
    if (!coordinatorFormValidator?.check()) return;
    const values = coordinatorFormValidator.values();
    try {
        await Store.createCoordinator({
            firstName: values.coordinatorFirstName,
            lastName: values.coordinatorLastName,
            email: values.coordinatorEmail,
            phone: values.coordinatorPhone,
            password: values.coordinatorPassword,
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
    event?.preventDefault();
    if (!technicianFormValidator?.check()) return;
    const values = technicianFormValidator.values();
    const vendorId = selectedVendorId("techVendor");

    try {
        await Store.createTechnician({
            firstName: values.techFirstName,
            lastName: values.techLastName,
            email: values.techEmail,
            phone: values.techPhone,
            password: values.techPassword,
            vendorId,
            vendorDbId: ownVendor()?.dbId,
            specialization: values.techSpecialization
        });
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
