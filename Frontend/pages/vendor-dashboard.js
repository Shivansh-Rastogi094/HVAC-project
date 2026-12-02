/**
 * Page: Vendor Management Dashboard (PB-004 / US004)
 */
window.Pages = window.Pages || {};

window.Pages["vendor-dashboard"] = function() {
    const user = Auth.getCurrentUser();
    const vendorId = user?.vendorId || "";
    const vendor = Store.vendors.find(item =>
        item.dbId === user?.vendorDbId ||
        item.id === vendorId ||
        item.name === user?.workspace
    );
    const vendorName = vendor?.name || user?.workspace || "Vendor workspace";
    const vendorTickets = Store.tickets.filter(ticket =>
        vendorId ? ticket.vendorId === vendorId : ticket.vendorName === vendorName
    );
    const technicians = Store.technicians.filter(technician =>
        vendorId ? technician.vendorId === vendorId : technician.vendorName === vendorName
    );
    const locations = Store.locations.filter(location =>
        vendorId ? location.vendorId === vendorId : location.vendorName === vendorName
    );

    const activeStatuses = ["Open", "Assigned", "In Progress"];
    const openTickets = vendorTickets.filter(ticket => activeStatuses.includes(ticket.status));
    const breached = vendorTickets.filter(ticket => ticket.slaState === "Breached");
    const atRisk = vendorTickets.filter(ticket => ticket.slaState === "At Risk");
    const completed = vendorTickets.filter(ticket => ticket.status === "Resolved" || ticket.status === "Closed");

    const kpiItems = [
        ["Active Tickets", openTickets.length, `Under ${vendorName}`, '<i class="bi bi-ticket-detailed" aria-hidden="true"></i>'],
        ["SLA Breaches", breached.length, "Immediate dispatch required", '<i class="bi bi-exclamation-octagon" aria-hidden="true"></i>'],
        ["Tickets At Risk", atRisk.length, "Due within 2-4 hours", '<i class="bi bi-alarm" aria-hidden="true"></i>'],
        ["Resolved / Closed", completed.length, "Current service history", '<i class="bi bi-check-circle" aria-hidden="true"></i>']
    ];

    const ticketStatuses = ["Open", "Assigned", "In Progress", "Resolved", "Closed"];
    const ticketCounts = ticketStatuses.map(status => ({
        label: status,
        value: vendorTickets.filter(ticket => ticket.status === status).length
    }));
    const ticketChart = UI.verticalBarChart(ticketCounts, {
        title: "Service tickets by status",
        ariaLabel: `Bar chart showing ${vendorTickets.length} ${vendorName} tickets grouped by status`,
        valueSuffix: "tickets"
    });

    const technicianLoads = technicians.map(technician => ({
        label: technician.name,
        value: vendorTickets.filter(ticket =>
            ticket.technicianId === technician.id && activeStatuses.includes(ticket.status)
        ).length
    }));
    const technicianChart = UI.horizontalBarChart(technicianLoads, {
        title: "Active tickets by technician",
        ariaLabel: `Horizontal bar chart showing active ticket assignments for ${vendorName} technicians`,
        valueSuffix: " tickets"
    });

    const urgentTicketRows = vendorTickets
        .filter(ticket => ticket.slaState === "Breached" || ticket.slaState === "At Risk" || ticket.priority === "Critical")
        .map(ticket => [
            `<b>${ticket.id}</b>`,
            ticket.locationName,
            UI.badge(ticket.priority),
            UI.badge(ticket.slaState),
            UI.badge(ticket.status),
            ticket.technicianName,
        ]);

    return `
        <div class="dashboard-heading">
            <div>
                <h1>${vendorName}</h1>
                <p>Vendor service delivery, ticket health, and technician workload.</p>
            </div>
            <a class="btn small" href="#tickets">View tickets</a>
        </div>

        ${UI.kpis(kpiItems)}

        <div class="grid two-col dashboard-panels">
            <article class="card">
                <div class="card-title">
                    <div>
                        <h3>Service ticket status</h3>
                        <p>Current workload across ${vendorTickets.length} tickets.</p>
                    </div>
                    <a href="#tickets">All tickets</a>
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

        <article class="card dashboard-activity">
            <div class="card-title">
                <div>
                    <h3>Service tickets requiring attention</h3>
                    <p>At-risk, breached, or critical tickets for your locations.</p>
                </div>
                <a href="#tickets">All tickets</a>
            </div>
            ${urgentTicketRows.length
                ? UI.table(["Ticket ID", "Customer Site", "Priority", "SLA State", "Status", "Technician"], urgentTicketRows)
                : `<p class="dashboard-empty">No tickets currently need attention.</p>`
            }
        </article>

        <article class="card dashboard-activity">
            <div class="card-title">
                <div>
                    <h3>Customer sites</h3>
                    <p>${locations.length} registered service locations for ${vendorName}.</p>
                </div>
                <a href="#customers">View customers</a>
            </div>
            ${locations.length ? `
                <div class="list">
                    ${locations.map(location => `
                        <div class="list-row">
                            <div>
                                <b>${location.name}</b>
                                <small>${location.address} · ${location.assetCount} registered units</small>
                            </div>
                            ${UI.badge(location.status)}
                        </div>
                    `).join("")}
                </div>
            ` : `<p class="dashboard-empty">No customer locations are assigned to this vendor.</p>`}
        </article>
    `;
};
