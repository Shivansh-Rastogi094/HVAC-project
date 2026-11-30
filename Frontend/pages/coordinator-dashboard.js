/**
 * Page: Service Coordinator Dashboard (PB-005 / US005)
 */
window.Pages = window.Pages || {};

window.Pages["coordinator-dashboard"] = function() {
    const openTickets = Store.tickets.filter(t => t.status === "Open" || t.status === "Assigned");
    const inProgress = Store.tickets.filter(t => t.status === "In Progress");
    const atRisk = Store.tickets.filter(t => t.slaState === "At Risk");
    const breached = Store.tickets.filter(t => t.slaState === "Breached");

    const kpiItems = [
        ["Priority Queue", openTickets.length, "Awaiting dispatch / response", "▤"],
        ["SLA At Risk", atRisk.length, "Expiring within 2-4 hours", "◷"],
        ["SLA Breached", breached.length, "Requires immediate escalation", "!"],
        ["In Field Execution", inProgress.length, "Technicians currently on site", "⚒"]
    ];

    const queueRows = Store.tickets
        .filter(t => t.status !== "Closed")
        .map(t => [
            `<a href="#" onclick="App.openTicketDetail('${t.id}'); return false;"><b>${t.id}</b></a><br><small style="color:${t.ownerCoordinatorName ? '#64748b' : '#b45309'}">${t.ownerCoordinatorName ? 'Owner: ' + t.ownerCoordinatorName : 'Unclaimed'}</small>`,
            `<b>${t.customerName}</b><br><small style="color:#64748b">${t.locationName}</small>`,
            `<span title="${t.description}">${t.title}</span>`,
            UI.badge(t.priority),
            UI.badge(t.slaState),
            `<small style="font-weight:700">${t.slaDueText}</small>`,
            UI.badge(t.status),
            `<b>${t.technicianName}</b>`
        ]);

    // Follow-ups are derived from live tickets, most urgent first.
    const me = Auth.getCurrentUser()?.id;
    const active = Store.tickets.filter(t => t.status !== "Closed");
    const followUps = [
        ...active.filter(t => t.slaState === "Breached" && t.status !== "Resolved").map(t => ({ id: t.id,
            title: `Escalate breached ticket ${t.id}`, desc: `${t.title} · ${t.locationName} · was due ${t.slaDueText}`, tag: "Urgent", badgeType: "red" })),
        ...active.filter(t => t.slaState === "At Risk" && t.status !== "Resolved").map(t => ({ id: t.id,
            title: `Follow up on ${t.id}`, desc: `${t.title} · ${t.technicianName} · due ${t.slaDueText}`, tag: "Due Soon", badgeType: "amber" })),
        ...active.filter(t => !t.ownerCoordinatorId).map(t => ({ id: t.id,
            title: `Claim and dispatch ${t.id}`, desc: `${t.priority} · ${t.title} · ${t.locationName}`, tag: "Unclaimed", badgeType: "amber" })),
        ...active.filter(t => t.status === "Resolved" && t.ownerCoordinatorId === me).map(t => ({ id: t.id,
            title: `Review and close ${t.id}`, desc: `${t.technicianName} resolved: ${t.resolutionNotes || t.title}`, tag: "Review", badgeType: "blue" }))
    ].slice(0, 6);

    return `
        <div class="callout warning" style="margin-bottom: 20px;">
            <strong>Dispatch Watchdog Active:</strong> Real-time SLA monitors are evaluating incoming calls and technician assignments. Tickets approaching breach require rapid escalation.
        </div>

        ${UI.kpis(kpiItems)}

        <div style="margin-top: 20px;">
            <article class="card">
                <div class="card-title">
                    <div>
                        <h3>Active Dispatch & Service Queue</h3>
                        <p>Real-time list of all commercial tickets governed by contractual SLAs.</p>
                    </div>
                    <a href="#" onclick="App.navigate('tickets'); return false;">All Tickets</a>
                </div>
                ${UI.table(["ID", "Customer & Site", "Issue Summary", "Priority", "SLA", "Time Remaining", "Status", "Technician"], queueRows)}
            </article>
        </div>

        <div class="grid two-col" style="margin-top: 20px;">
            <article class="card">
                <div class="card-title">
                    <div>
                        <h3>Coordinator Escalation Follow-ups</h3>
                        <p>High-priority operational actions requiring dispatcher intervention.</p>
                    </div>
                </div>
                <div class="list">
                    ${followUps.length === 0 ? `<div class="list-row"><div><b>Nothing needs attention</b><small>No breached, at-risk, unclaimed or resolved tickets waiting on you.</small></div></div>` : ""}
                    ${followUps.map(f => `
                        <div class="list-row">
                            <div>
                                <b><a href="#" onclick="App.openTicketDetail('${f.id}'); return false;">${f.title}</a></b>
                                <small>${f.desc}</small>
                            </div>
                            <span class="badge ${f.badgeType}">${f.tag}</span>
                        </div>
                    `).join("")}
                </div>
            </article>

            <article class="card">
                <div class="card-title">
                    <div>
                        <h3>Technician Availability Status</h3>
                        <p>Field specialist current capacity and assignment count.</p>
                    </div>
                    <a href="#" onclick="App.navigate('technicians'); return false;">View all</a>
                </div>
                <div class="list">
                    ${Store.technicians.map(t => `
                        <div class="list-row">
                            <div>
                                <b>${t.name} (${t.id})</b>
                                <small>${t.vendorName} · ${t.specialization}</small>
                            </div>
                            <div>
                                <span class="badge ${t.activeTickets >= 3 ? 'amber' : 'green'}">${t.activeTickets} Active Jobs</span>
                            </div>
                        </div>
                    `).join("")}
                </div>
            </article>
        </div>
    `;
};
