/**
 * Page: End User / Facility Manager Dashboard
 */
window.Pages = window.Pages || {};

window.Pages["enduser-dashboard"] = function() {
    const user = Auth.getCurrentUser();
    const customer = Store.customers.find(item =>
        item.dbId === user?.customerId ||
        item.id === user?.customerId ||
        item.name === user?.customerName ||
        item.name === user?.workspace
    );
    const customerName = customer?.name || user?.customerName || user?.workspace || "Your organization";
    const mySites = Store.locations.filter(location =>
        customer
            ? location.customerId === customer.id || location.customerName === customer.name
            : location.customerName === customerName
    );
    const siteIds = new Set(mySites.map(site => site.id));
    const myAssets = Store.assets.filter(asset => siteIds.has(asset.siteId));
    const myTickets = Store.tickets.filter(ticket =>
        customer
            ? ticket.customerId === customer.id || ticket.customerName === customer.name
            : ticket.customerName === customerName
    );
    const activeStatuses = ["Open", "Assigned", "In Progress"];
    const activeRequests = myTickets.filter(ticket => activeStatuses.includes(ticket.status));
    const cities = [...new Set(mySites.map(l => l.city).filter(Boolean))];

    const kpiItems = [
        ["Registered Equipment", myAssets.length, "Across your facilities", '<i class="bi bi-cpu" aria-hidden="true"></i>'],
        ["Active Service Requests", activeRequests.length, "Being serviced by vendor", '<i class="bi bi-ticket-detailed" aria-hidden="true"></i>'],
        ["Maintained Locations", mySites.length, cities.length ? cities.slice(0, 3).join(" · ") + (cities.length > 3 ? " …" : "") : "Customer sites in your portfolio", '<i class="bi bi-geo-alt" aria-hidden="true"></i>'],
        ["Completed Repairs", myTickets.filter(ticket => ticket.status === "Closed" || ticket.status === "Resolved").length, "Historical jobs", '<i class="bi bi-check-circle" aria-hidden="true"></i>']
    ];

    const ticketStatuses = ["Open", "Assigned", "In Progress", "Resolved", "Closed"];
    const ticketCounts = ticketStatuses.map(status => ({
        label: status,
        value: myTickets.filter(ticket => ticket.status === status).length
    }));
    const ticketChart = UI.verticalBarChart(ticketCounts, {
        title: "Service requests by status",
        ariaLabel: `Bar chart showing ${myTickets.length} service requests for ${customerName}`,
        valueSuffix: "tickets"
    });

    const assetCategories = Object.entries(myAssets.reduce((counts, asset) => {
        counts[asset.category] = (counts[asset.category] || 0) + 1;
        return counts;
    }, {})).map(([label, value]) => ({ label, value }));
    const assetChart = UI.horizontalBarChart(assetCategories, {
        title: "Equipment by category",
        ariaLabel: `Horizontal bar chart showing ${myAssets.length} registered assets by equipment category for ${customerName}`,
        valueSuffix: " units"
    });

    return `
        <div class="callout info" style="margin-bottom: 20px;">
            <strong>Customer Facility Portal:</strong> Welcome to the client hub for <b>${customerName}</b>. Monitor your registered HVAC equipment, submit service requests, and track real-time vendor response.
        </div>

        ${UI.kpis(kpiItems)}

        <div class="grid two-col dashboard-panels">
            <article class="card">
                <div class="card-title">
                    <div>
                        <h3>Service request status</h3>
                        <p>Current service requests across your facilities.</p>
                    </div>
                    <a href="#tickets">All tickets</a>
                </div>
                <div class="dashboard-chart-frame">${ticketChart}</div>
            </article>

            <article class="card">
                <div class="card-title">
                    <div>
                        <h3>Equipment by category</h3>
                        <p>Registered HVAC and refrigeration units at your sites.</p>
                    </div>
                    <a href="#assets">All assets</a>
                </div>
                <div class="dashboard-chart-frame">${assetChart}</div>
            </article>
        </div>

        <div class="grid two-col" style="margin-top: 20px;">
            <article class="card">
                <div class="card-title">
                    <div>
                        <h3>Recent Service Requests</h3>
                        <p>Track the progress of tickets logged for your equipment.</p>
                    </div>
                    <a href="#" onclick="App.navigate('tickets'); return false;">All Tickets</a>
                </div>
                ${UI.table(
                    ["Ticket ID", "Equipment Unit", "Reported Issue", "Status", "Vendor"],
                    myTickets.map(t => [
                        `<a href="#" onclick="App.openTicketDetail('${t.id}'); return false;"><b>${t.id}</b></a>`,
                        t.assetName,
                        t.title,
                        UI.badge(t.status),
                        t.vendorName || "Awaiting dispatch",
                    ])
                )}
            </article>

            <article class="card">
                <div class="card-title">
                    <div>
                        <h3>My Maintained Equipment</h3>
                        <p>HVAC and commercial refrigeration units at your sites.</p>
                    </div>
                    <a href="#" onclick="App.navigate('assets'); return false;">All assets</a>
                </div>
                <div class="list">
                    ${myAssets.slice(0, 4).map(a => `
                        <div class="list-row">
                            <div>
                                <b>${a.id} · ${a.category}</b>
                                <small>${a.manufacturer} ${a.model} (${a.locationName})</small>
                            </div>
                            ${UI.badge(a.status)}
                        </div>
                    `).join("")}
                </div>
            </article>
        </div>

        <div class="grid two-col" style="margin-top: 20px;">
            <article class="card">
                <div class="card-title">
                    <div>
                        <h3>Facility Locations</h3>
                        <p>Sites serviced under current maintenance contracts.</p>
                    </div>
                    <a href="#" onclick="App.navigate('locations'); return false;">All Locations</a>
                </div>
                <div class="list">
                    ${mySites.map(s => `
                        <div class="list-row">
                            <div>
                                <b>${s.name}</b>
                                <small>${s.address} · Serviced by ${s.vendorName}</small>
                            </div>
                            <span class="badge green">${s.assetCount} Units</span>
                        </div>
                    `).join("")}
                </div>
            </article>

            <article class="card">
                <div class="card-title">
                    <div>
                        <h3>Need Urgent Support?</h3>
                        <p>Emergency breakdown protocol for refrigeration and critical chillers.</p>
                    </div>
                </div>
                <div style="font-size: 13px; line-height: 1.6; color: #475569;">
                    <p style="margin-bottom: 12px;">
                        For critical temperature failures (walk-in coolers, freezer racks, or hospital chillers), submit a <b>Critical Priority</b> ticket for the fastest response and resolution targets.
                    </p>
                    <button class="btn primary" onclick="App.openCreateTicketModal()">Submit Emergency Request</button>
                </div>
            </article>
        </div>
    `;
};

