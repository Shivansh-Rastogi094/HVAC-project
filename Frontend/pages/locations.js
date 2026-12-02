/**
 * Page: Customer Sites & Facility Locations (PB-021 / US020)
 */
window.Pages = window.Pages || {};

function escapeLocationHtml(value) {
    return String(value == null ? "" : value).replace(/[&<>"']/g, character => ({
        "&": "&amp;",
        "<": "&lt;",
        ">": "&gt;",
        '"': "&quot;",
        "'": "&#39;"
    })[character]);
}

function formatLocationTimeZone(timeZone) {
    if (!timeZone) return "Local time";
    return new Intl.DateTimeFormat("en-IN", { timeZone, timeZoneName: "short" })
        .formatToParts(new Date())
        .find(part => part.type === "timeZoneName")?.value || "Local time";
}

let locationPageRows = [];
let locationPagination = null;
let locationPaginationReady = false;
let locationPaginationSource = null;

function getVisibleLocations() {
    return Store.visibleLocations();
}

function getLocationPagination(locations) {
    if (locationPagination && locationPaginationSource !== Store.locations) {
        // Store reloaded from the API since the list was built: show the fresh data.
        locationPaginationSource = Store.locations;
        locationPaginationReady = false;
        locationPagination.setData(locations);
        locationPaginationReady = true;
    }
    if (!locationPagination) {
        locationPaginationSource = Store.locations;
        locationPagination = App.createPagination(
            locations,
            6,
            (paginatedData, pageInfo) => {
                locationPageRows = paginatedData;
                if (locationPaginationReady && location.hash.replace(/^#/, "") === "locations") {
                    Router.loadCurrentPage();
                }
            },
            "locations",
            {
                searchText: location => [
                    location.id,
                    location.name,
                    location.customerName,
                    location.address,
                    location.city,
                    location.vendorName,
                    location.operatingHours,
                    location.accessNotes,
                    location.status,
                ].join(" "),
                filters: { vendor: location => location.vendorName },
            }
        );
        locationPagination.update();
        locationPaginationReady = true;
    }
    return locationPagination;
}

window.Pages["locations"] = function() {
    const user = Auth.getCurrentUser();
    const isEndUser = user && user.roleKey === "enduser";
    const locations = getVisibleLocations(user);
    getLocationPagination(locations);

    return `
        <article class="card">
            <div class="card-title">
                <div>
                    <h3>${isEndUser ? "My Locations" : "Customer Sites & Facility Locations"}</h3>
                    <p>${isEndUser ? "View and add facilities registered to your account." : "Manage customer facilities and service locations."}</p>
                </div>
                ${isEndUser ? `<button class="btn primary" onclick="openCreateLocationModal()">+ Add New Location</button>` : ""}
            </div>
            <div class="table-tools">
                <input class="filter-input" placeholder="Search customer sites, address, city or vendor..." data-filter onkeyup="App.globalSearch()">
                ${isEndUser ? "" : `
                <select class="filter-input" data-card data-column="vendor" onchange="App.globalSearch()">
                    <option value="">All Vendors</option>
                    ${[...new Set(Store.locations.map(l => l.vendorName).filter(Boolean))].sort().map(name => `<option value="${escapeLocationHtml(name)}">${escapeLocationHtml(name)}</option>`).join("")}
                </select>
                <button class="btn primary" onclick="openCreateLocationModal()">+ Add Location</button>
                `}
            </div>

            <div class="grid three-col">
                ${locationPageRows.length ? locationPageRows.map(l => `
                    <article class="site-card" data-card data-vendor="${escapeLocationHtml(l.vendorName)}">
                        <div>
                            <div style="display:flex; justify-content:space-between; align-items:flex-start; margin-bottom: 6px;">
                                <span style="font-size:10px; font-weight:700; color:#64748b;">${escapeLocationHtml(l.id)}</span>
                                ${UI.badge(l.status)}
                            </div>
                            <h3>${escapeLocationHtml(l.name)}</h3>
                            <p>${escapeLocationHtml(l.address)}</p>
                            <div style="font-size: 12px; color: #475569; margin-bottom: 12px;">
                                <div><b>Customer:</b> ${escapeLocationHtml(l.customerName)}</div>
                                <div><b>Vendor:</b> ${escapeLocationHtml(l.vendorName || "Pending assignment")}</div>
                                <div><b>Hours:</b> ${escapeLocationHtml(l.operatingHours || "Not provided")}</div>
                            </div>
                            <div class="callout" style="padding: 8px 12px; font-size: 11px; margin-bottom: 12px; background: #f8fafc;">
                                <b>Access Notes:</b> ${escapeLocationHtml(l.accessNotes || "No access notes provided.")}
                            </div>
                        </div>
                        <div>
                            <div class="site-meta">
                                <span><i class="bi bi-cpu" aria-hidden="true"></i> <b>${Number(l.assetCount) || 0}</b> HVAC Units</span>
                                <span title="Time zone: ${escapeLocationHtml(l.timezone || "Not specified")}">
                                    <i class="bi bi-clock" aria-hidden="true"></i> ${escapeLocationHtml(formatLocationTimeZone(l.timezone))}
                                </span>
                            </div>
                        </div>
                    </article>
                `).join("") : `<p class="callout info">${isEndUser && !locations.length ? "No locations are registered to your account yet. Add a location to get started." : "No locations match your search."}</p>`}
            </div>
            ${UI.pagination(locationPagination.getPageInfo(), "locations")}
        </article>
    `;
};


/* ===== Add Location (shared by end users and staff) ===== */
let locationFormValidator = null;

function openCreateLocationModal() {
    const user = Auth.getCurrentUser();
    const modal = document.getElementById("modalContainer");
    if (!modal || !user) return;
    const isEndUser = user.roleKey === "enduser";
    const esc = escapeLocationHtml;

    const staffFields = isEndUser ? "" : `
        <div class="form-group">
            <label for="locCustomer">Customer *</label>
            <select id="locCustomer">
                <option value="">Select customer</option>
                ${Store.customers.map(c => `<option value="${esc(c.id)}">${esc(c.name)} (${esc(c.id)})</option>`).join("")}
            </select>
        </div>
        <div class="form-group">
            <label for="locVendor">Assigned Vendor *</label>
            <select id="locVendor">
                <option value="">Select vendor</option>
                ${Store.vendors.map(v => `<option value="${esc(v.id)}">${esc(v.name)}</option>`).join("")}
            </select>
        </div>`;

    modal.innerHTML = `
        <div class="modal-overlay">
            <div class="modal large">
                <div class="modal-header">
                    <h2>${isEndUser ? "Add New Location" : "Add Customer Site / Location"}</h2>
                    <button class="close-btn" type="button" aria-label="Close" onclick="closeModal()"><i class="bi bi-x-lg" aria-hidden="true"></i></button>
                </div>
                <div class="modal-body">
                    ${isEndUser ? `<p style="margin-bottom:16px;color:#64748b;">Add a facility to ${esc(user.workspace || user.name)}. Fields marked * are required.</p>` : ""}
                    <form id="locationForm" class="form-grid" novalidate onsubmit="return false;">
                        ${staffFields}
                        <div class="form-group">
                            <label for="locName">Location Name *</label>
                            <input id="locName" type="text" maxlength="100" autocomplete="off" placeholder="e.g. Andheri Distribution Centre">
                        </div>
                        <div class="form-group">
                            <label for="locAddress">Street Address *</label>
                            <input id="locAddress" type="text" maxlength="200" autocomplete="street-address" placeholder="e.g. Plot 14, MIDC Road, Andheri East">
                        </div>
                        <div class="form-group">
                            <label for="locState">State / Union Territory *</label>
                            <select id="locState" autocomplete="address-level1">${IndiaAddress.stateOptions()}</select>
                        </div>
                        <div class="form-group">
                            <label for="locPin">PIN Code *</label>
                            <input id="locPin" type="text" inputmode="numeric" maxlength="6" autocomplete="postal-code" placeholder="6-digit PIN, e.g. 400069">
                        </div>
                        <div class="form-group">
                            <label for="locCity">City *</label>
                            <input id="locCity" type="text" maxlength="75" autocomplete="address-level2" placeholder="e.g. Mumbai">
                        </div>
                        <div class="form-group">
                            <label for="locContactName">Site Contact Name *</label>
                            <input id="locContactName" type="text" maxlength="100" autocomplete="name" placeholder="e.g. Anil Deshpande">
                        </div>
                        <div class="form-group">
                            <label for="locContactPhone">Site Contact Mobile *</label>
                            <input id="locContactPhone" type="tel" maxlength="14" autocomplete="tel" placeholder="10-digit mobile, e.g. 9876543210">
                        </div>
                        <div class="form-group" style="grid-column:1 / -1;">
                            <label>Operating Hours *</label>
                            ${HoursPicker.render("locHours")}
                        </div>
                        <div class="form-group" style="grid-column:1 / -1;">
                            <label for="locNotes">Access Notes <span style="font-weight:400;color:#94a3b8">(optional)</span></label>
                            <textarea id="locNotes" rows="3" maxlength="500" placeholder="e.g. Report to security at Gate 2; ladder access to rooftop units"></textarea>
                        </div>
                    </form>
                </div>
                <div class="modal-footer">
                    <button class="btn" type="button" onclick="closeModal()">Cancel</button>
                    <button class="btn primary" type="button" id="locSubmit" disabled onclick="saveLocation()">${isEndUser ? "Add Location" : "Create Location"}</button>
                </div>
            </div>
        </div>`;
    modal.style.display = "flex";

    const { rules, first } = FormValidator;
    const text = (label, min, max, pattern, patternMessage) => value => first(
        rules.required(label, value), () => rules.length(label, value, min, max),
        () => pattern && !pattern.test(value) ? patternMessage : "");

    const fields = {
        locName: { validate: text("Location name", 2, 100, /^[A-Za-z0-9][A-Za-z0-9 .,&'()\/#-]*$/, "Location name can contain letters, numbers, spaces and . , & ' ( ) / # -") },
        locAddress: { validate: text("Street address", 5, 200, /[A-Za-z]/, "Street address must include a street or area name.") },
        locState: { validate: value => rules.required("State", value) },
        locPin: {
            watch: ["locState"],
            validate: (value, all) => IndiaAddress.validatePin(value, all.locState),
            async asyncValidate(value, all) {
                const info = await IndiaAddress.lookupPin(value);
                if (!info) return "";  // lookup service unreachable: the format and zone checks already passed
                if (!info.found) return "This PIN code does not exist in India Post records.";
                if (all.locState && info.state && !IndiaAddress.sameState(info.state, all.locState))
                    return `PIN ${value} belongs to ${info.state}, not ${all.locState}.`;
                const city = document.getElementById("locCity");
                if (city && !city.value.trim() && info.district) { city.value = info.district; locationFormValidator?.revalidate("locCity"); }
                return "";
            }
        },
        locCity: { validate: text("City", 2, 75, /^[A-Za-z][A-Za-z .'-]*$/, "City can contain only letters, spaces, dots, apostrophes and hyphens.") },
        locContactName: { validate: value => first(rules.required("Site contact name", value), () => rules.length("Site contact name", value, 2, 100), () => rules.personName("Site contact name", value)) },
        locContactPhone: { validate: value => first(rules.required("Site contact mobile", value), () => rules.indianMobile(value)) },
        locHours: { read: () => HoursPicker.toText("locHours"), validate: () => HoursPicker.validate("locHours") },
        locNotes: { validate: value => value.length > 500 ? "Access notes must be at most 500 characters." : "" }
    };
    if (!isEndUser) {
        fields.locCustomer = { validate: value => rules.required("Customer", value) };
        fields.locVendor = { validate: value => rules.required("Vendor", value) };
    }
    // Digits only in the PIN box.
    document.getElementById("locPin").addEventListener("input", event => { event.target.value = event.target.value.replace(/\D/g, "").slice(0, 6); });
    HoursPicker.bind("locHours");
    locationFormValidator = FormValidator.attach(fields, document.getElementById("locSubmit"));
}

// End users and staff share the same validated form.
function openEndUserCreateLocationModal() {
    openCreateLocationModal();
}

async function saveLocation() {
    const user = Auth.getCurrentUser();
    if (!locationFormValidator || !locationFormValidator.check()) {
        App.showToast("Please fix the highlighted fields.", "error");
        return;
    }
    const v = locationFormValidator.values();
    const isEndUser = user?.roleKey === "enduser";
    let customerId = v.locCustomer;
    if (isEndUser) {
        const customer = Store.customers.find(c => c.dbId === user.customerId || c.name === user.workspace ||
            c.email.toLowerCase() === (user.email || "").toLowerCase());
        if (!customer) { App.showToast("Your account is not linked to a customer record.", "error"); return; }
        customerId = customer.id;
    }
    const button = document.getElementById("locSubmit");
    if (button) button.disabled = true;
    try {
        await Store.createLocation({
            name: v.locName, customerId, vendorId: v.locVendor || null, addressLine: v.locAddress, city: v.locCity,
            state: v.locState, postalCode: v.locPin, siteContactName: v.locContactName,
            siteContactPhone: v.locContactPhone.replace(/^(\+91|91|0)[\s-]?/, "").replace(/[\s-]/g, ""),
            timezone: "Asia/Kolkata", operatingHours: v.locHours, accessNotes: v.locNotes
        });
    } catch (error) {
        App.showToast(error.message || "Could not add location.", "error");
        if (button) button.disabled = false;
        return;
    }
    closeModal();
    App.showToast("Location added successfully.", "success");
    if (!App.refreshPagination("locations", getVisibleLocations())) Router.loadCurrentPage();
}

const saveEndUserLocation = saveLocation;


function closeModal() {
    const modal = document.getElementById("modalContainer");


    if (!modal) return;


    modal.style.display = "none";
    modal.innerHTML = "";
}


// Aliases for navigation
window.Pages["my-sites"] = window.Pages["locations"];
window.saveEndUserLocation = saveEndUserLocation;
