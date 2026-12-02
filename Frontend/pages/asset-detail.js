window.Pages = window.Pages || {};

/* ==========================================
   PAGE: Asset detail, built from the asset record and its service tickets.
========================================== */

window.Pages["asset-detail"] = function () {
    const esc = value => String(value ?? "").replace(/[&<>"']/g, c => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;" }[c]));
    const a = Store.selectedAsset && (Store.assets.find(x => x.id === Store.selectedAsset.id) || Store.selectedAsset);

    if (!a) {
        return `
            <div class="card">
                <h2>Asset Not Found</h2>
                <a href="#" onclick="App.navigate('assets');return false;"><i class="bi bi-arrow-left" aria-hidden="true"></i> Back to Assets</a>
            </div>
        `;
    }

    const site = Store.locations.find(l => l.id === a.siteId);
    const tickets = Store.tickets.filter(t => t.assetId === a.id);
    const repairs = tickets.filter(t => t.status === "Resolved" || t.status === "Closed");
    const ticketLink = t => `<a href="#" onclick="App.openTicketDetail('${esc(t.id)}'); return false;"><b>${esc(t.id)}</b></a>`;
    const technicianCell = t => {
        const tech = Store.technicians.find(x => x.dbId === t.technicianDbId);
        return tech
            ? `${esc(t.technicianName)} <button class="btn small" onclick="openTechnicianDetail('${esc(tech.id)}')">Details</button>`
            : esc(t.technicianName);
    };
    const show = value => value ? esc(value) : "Not recorded";

    const repairRows = repairs.map(t => [
        esc(t.createdAt),
        ticketLink(t),
        esc(t.title),
        esc(t.technicianName),
        t.resolutionNotes ? esc(t.resolutionNotes) : "No notes recorded"
    ]);

    const relatedTicketRows = tickets.map(t => [
        ticketLink(t),
        UI.badge(t.priority),
        UI.badge(t.status),
        UI.badge(t.slaState),
        technicianCell(t)
    ]);

    return `
    <div style="margin-bottom:20px;">
        <a href="#" onclick="App.navigate('assets');return false;"><i class="bi bi-arrow-left" aria-hidden="true"></i> Back to Assets</a>
    </div>

    <article class="card">
        <div style="display:flex; justify-content:space-between; align-items:center; flex-wrap:wrap; gap:12px;">
            <div>
                <h1>${esc(a.id)}</h1>
                <p>${esc(a.category)}</p>
            </div>
            <div style="display:flex; gap:8px; align-items:center;">
                ${UI.badge(a.status)}
                ${Auth.getCurrentUser()?.roleKey !== "technician" && a.status === "Active"
                    ? `<button class="btn primary" onclick="App.openCreateTicketModal('${esc(a.id)}')">Raise Ticket for this Unit</button>` : ""}
            </div>
        </div>
    </article>

    <div class="grid two-col">
        <article class="card">
            <h2>Asset Information</h2>
            <div class="info-grid">
                <div class="info-item"><small>Asset ID</small><strong>${esc(a.id)}</strong></div>
                <div class="info-item"><small>Asset Type</small><strong>${esc(a.category)}</strong></div>
                <div class="info-item"><small>Status</small><strong>${esc(a.status)}</strong></div>
                <div class="info-item"><small>Location</small><strong>${show(a.locationName)}</strong></div>
                <div class="info-item"><small>Customer</small><strong>${show(site?.customerName)}</strong></div>
                <div class="info-item"><small>Serviced By</small><strong>${show(site?.vendorId ? site.vendorName : "")}</strong></div>
            </div>
        </article>

        <article class="card">
            <h2>Equipment Specifications</h2>
            <div class="info-grid">
                <div class="info-item"><small>Manufacturer</small><strong>${show(a.manufacturer)}</strong></div>
                <div class="info-item"><small>Model</small><strong>${show(a.model)}</strong></div>
                <div class="info-item"><small>Serial Number</small><strong>${show(a.serial)}</strong></div>
                <div class="info-item"><small>Refrigerant</small><strong>${show(a.refrigerant)}</strong></div>
                <div class="info-item"><small>Install Date</small><strong>${show(a.installDate)}</strong></div>
                <div class="info-item"><small>Warranty State</small><strong>${show(a.warrantyState)}</strong></div>
                <div class="info-item"><small>Warranty Ends</small><strong>${show(a.warrantyEnd)}</strong></div>
            </div>
        </article>
    </div>

    <article class="card">
        <h2>Site Access</h2>
        <div class="info-grid">
            <div class="info-item"><small>Address</small><strong>${show(site?.address)}</strong></div>
            <div class="info-item"><small>Operating Hours</small><strong>${show(site?.operatingHours)}</strong></div>
            <div class="info-item"><small>Access Instructions</small><strong>${show(site?.accessNotes)}</strong></div>
        </div>
    </article>

    <article class="card">
        <h2>Repair History</h2>
        <div style="overflow-x:auto;">
            ${repairRows.length
                ? UI.table(["Raised", "Ticket", "Issue", "Technician", "Resolution"], repairRows)
                : `<p style="color:#64748b">No resolved or closed tickets for this asset yet.</p>`}
        </div>
    </article>

    <article class="card">
        <h2>Related Tickets</h2>
        <div style="overflow-x:auto;">
            ${relatedTicketRows.length
                ? UI.table(["Ticket", "Priority", "Status", "SLA", "Assigned Technician"], relatedTicketRows)
                : `<p style="color:#64748b">No tickets have been raised for this asset.</p>`}
        </div>
    </article>
    `;
};


window.closeModal = function() {
    const modal = document.getElementById("modalContainer");
    if (!modal) return;
    modal.style.display = "none";
    modal.innerHTML = "";
};
