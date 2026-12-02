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
        ["Priority Queue", openTickets.length, "Awaiting dispatch / response", '<i class="bi bi-ticket-detailed" aria-hidden="true"></i>'],
        ["SLA At Risk", atRisk.length, "Expiring within 2-4 hours", '<i class="bi bi-alarm" aria-hidden="true"></i>'],
        ["SLA Breached", breached.length, "Requires immediate escalation", '<i class="bi bi-exclamation-octagon" aria-hidden="true"></i>'],
        ["In Field Execution", inProgress.length, "Technicians currently on site", '<i class="bi bi-tools" aria-hidden="true"></i>']
    ];

    const ticketStatuses = ["Open", "Assigned", "In Progress", "Resolved", "Closed"];
    const ticketCounts = ticketStatuses.map(status => ({
        label: status,
        value: Store.tickets.filter(ticket => ticket.status === status).length
    }));
    const ticketChart = UI.verticalBarChart(ticketCounts, {
        title: "Service tickets by status",
        ariaLabel: `Bar chart showing ${Store.tickets.length} tickets grouped by status`,
        valueSuffix: "tickets"
    });

    const activeStatuses = ["Open", "Assigned", "In Progress"];
    const technicianLoads = Store.technicians.map(technician => ({
        label: `${technician.name} · ${technician.id}`,
        value: Store.tickets.filter(ticket =>
            ticket.technicianId === technician.id && activeStatuses.includes(ticket.status)
        ).length
    }));
    const technicianChart = UI.horizontalBarChart(technicianLoads, {
        title: "Active tickets by technician",
        ariaLabel: "Horizontal bar chart showing active ticket assignments by technician",
        valueSuffix: " tickets"
    });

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

        <div class="grid two-col dashboard-panels">
            <article class="card">
                <div class="card-title">
                    <div>
                        <h3>Service ticket status</h3>
                        <p>Current workload across ${Store.tickets.length} tickets.</p>
                    </div>
                    <a href="#tickets">Ticket queue</a>
                </div>
                <div class="dashboard-chart-frame">${ticketChart}</div>
            </article>

            <article class="card">
                <div class="card-title">
                    <div>
                        <h3>Technician workload</h3>
                        <p>Open, assigned, and in-progress tickets by technician.</p>
                    </div>
                    <a href="#technicians">Technician roster</a>
                </div>
                <div class="dashboard-chart-frame">${technicianChart}</div>
            </article>
        </div>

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

        <article class="card dashboard-activity">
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
    `;
};
