/**
 * Page: Technician Mobile Dashboard (PB-009 / US009)
 */
window.Pages = window.Pages || {};


window.Pages["technician-dashboard"] = function() {
    const esc = value => String(value ?? "").replace(/[&<>"']/g, c => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;" }[c]));
    const user = Auth.getCurrentUser() || {};
    const isTechnician = user.roleKey === "technician";
    const techName = user.name || "Technician";
    const techId = user.employeeId || "Not set";
    const spec = user.specialization || "General";
    const vendorName = user.vendorName || "Independent";

    if (isTechnician) {
        setTimeout(async () => {
            const select = document.getElementById("myTechnicianAvailability");
            if (!select) return;
            try {
                const profile = await HvacApi.technicianSchedule(user.id, user.id);
                select.value = profile.technician.availability;
                select.disabled = profile.technician.availability === "OnJob";
            } catch (error) {
                select.disabled = true;
                App.showToast(error.message || "Could not load your availability.", "error");
            }
        }, 0);
    }

    // Tickets assigned to the signed-in technician (the API already scopes the list to them).
    const myTickets = Store.tickets.filter(t => t.technicianDbId === user.id);
    const inProgress = myTickets.filter(t => t.status === "In Progress");
    const completed = myTickets.filter(t => t.status === "Resolved" || t.status === "Closed");
    const openTickets = myTickets.filter(t => t.status !== "Resolved" && t.status !== "Closed");

    // Access details for the sites of the technician's open jobs.
    const siteIds = [...new Set(openTickets.map(t => t.siteId))];
    const mySites = Store.locations.filter(l => siteIds.includes(l.id));

    const kpiItems = [
        ["My Assigned Jobs", myTickets.length, "Total assigned work", '<i class="bi bi-ticket-detailed" aria-hidden="true"></i>'],
        ["Currently In Progress", inProgress.length, "Active field tasks", '<i class="bi bi-tools" aria-hidden="true"></i>'],
        ["SLA At Risk / Breached", openTickets.filter(t => t.slaState === "At Risk" || t.slaState === "Breached").length, "High priority jobs", '<i class="bi bi-exclamation-octagon" aria-hidden="true"></i>'],
        ["Completed", completed.length, "Resolved or closed tickets", '<i class="bi bi-check-circle" aria-hidden="true"></i>']
    ];


    return `
        <article class="card" style="margin-bottom: 20px;">
            <div class="profile-strip" style="border-bottom: none; margin-bottom: 0; padding-bottom: 0;">
                <div class="profile-avatar">${esc(techName.split(" ").map(n => n[0]).join("").slice(0, 2))}</div>
                <div>
                    <h2>${esc(techName)}</h2>
                    <p>${esc(spec)} · ${esc(vendorName)}</p>
                    <small>Employee ID: <b>${esc(techId)}</b></small>
                    ${isTechnician ? `<div style="margin-top:10px">
                        <label for="myTechnicianAvailability" style="font-size:12px;font-weight:600">Availability</label>
                        <select id="myTechnicianAvailability" onchange="App.setTechnicianAvailability(${Number(user.id)}, this.value)">
                            <option value="Available">Available</option>
                            <option value="OffDuty">Off Duty</option>
                            <option value="OnJob" disabled>On Job</option>
                        </select>
                    </div>` : ""}
                </div>
            </div>
        </article>


        ${UI.kpis(kpiItems)}


        <div style="margin-top: 20px;">
            <div class="card-title">
                <div>
                    <h3>My Assigned Field Service Tickets</h3>
                    <p>Select a job to view building access instructions, post diagnostic updates, or log repairs.</p>
                </div>
            </div>


            <div style="display: flex; flex-direction: column; gap: 14px;">
                ${myTickets.length === 0 ? `<article class="card"><p style="color:#64748b">No tickets are assigned to you yet.</p></article>` : ""}
                ${myTickets.map(t => `
                    <article class="card" style="border-left: 5px solid ${t.slaState === 'Breached' ? '#ef4444' : t.slaState === 'At Risk' ? '#f59e0b' : '#3b82f6'};">
                        <div style="display: flex; justify-content: space-between; align-items: flex-start; margin-bottom: 10px;">
                            <div>
                                <span style="font-size: 11px; font-weight: 700; color: #64748b;">${esc(t.id)} · ${esc(t.locationName)}</span>
                                <h3 style="font-size: 17px; margin-top: 2px;">${esc(t.title)}</h3>
                            </div>
                            <div style="display: flex; gap: 6px;">
                                ${UI.badge(t.priority)}
                                ${UI.badge(t.slaState)}
                                ${UI.badge(t.status)}
                            </div>
                        </div>


                        <p style="font-size: 13px; color: #475569; margin-bottom: 12px; line-height: 1.5;">
                            <b>Reported Issue:</b> ${esc(t.description)}
                        </p>


                        <div class="info-grid" style="margin-bottom: 14px; background: #f8fafc;">
                            <div class="info-item">
                                <small>Equipment Unit</small>
                                <strong>${esc(t.assetName)} (${esc(t.assetId)})</strong>
                            </div>
                            <div class="info-item">
                                <small>Target SLA</small>
                                <strong>${esc(t.slaDueText)}</strong>
                            </div>
                            <div class="info-item">
                                <small>Reported By</small>
                                <strong>${esc(t.raisedBy)}</strong>
                            </div>
                        </div>


                        <div style="display: flex; justify-content: space-between; align-items: center; border-top: 1px solid #e2e8f0; padding-top: 12px;">
                            <div style="font-size: 12px; color: #64748b;">
                                Created: ${esc(t.createdAt)}
                            </div>
                            <div style="display: flex; gap: 8px;">
                                <button class="btn" onclick="App.openTicketDetail('${esc(t.id)}')">View Details & Comments</button>
                                ${t.status === 'Assigned' ? `
                                    <button class="btn primary" onclick="App.startTicketWork('${esc(t.id)}')">Start Work</button>
                                ` : ''}
                                ${t.status === 'In Progress' ? `
                                    <button class="btn primary" onclick="App.openResolveModal('${esc(t.id)}')">Submit Resolution</button>
                                ` : ''}
                            </div>
                        </div>
                    </article>
                `).join("")}
            </div>
        </div>


        <div style="margin-top: 25px;">
            <article class="card">
                <div class="card-title">
                    <div>
                        <h3>Assigned Customer Site Access Details</h3>
                        <p>Access instructions and on-site contacts for the sites of your open jobs.</p>
                    </div>
                </div>
                <div class="list">
                    ${mySites.length === 0 ? `<div class="list-row"><div><small>No open jobs, so no site access details to show.</small></div></div>` : ""}
                    ${mySites.map(s => `
                        <div class="list-row">
                            <div>
                                <b>${esc(s.customerName)} — ${esc(s.name)}</b>
                                <small>${esc(s.address)} · ${esc(s.accessNotes)}</small>
                            </div>
                        </div>
                    `).join("")}
                </div>
            </article>
        </div>
    `;
};
