/**
 * Page: Super Admin Group Dashboard (PB-003 / US003)
 */
window.Pages = window.Pages || {};

window.Pages["dashboard"] = function() {
    const uniqueById = items => [...new Map(items.map(item => [item.id, item])).values()];
    const vendors = uniqueById(Store.vendors);
    const customers = uniqueById(Store.customers);

    const kpiItems = [
        ["Vendors", vendors.length, "Across the platform", "▤"],
        ["Customers", customers.length, "Canonical customer records", "♧"],
        ["Locations", uniqueById(Store.locations).length, "Registered customer sites", "⌖"],
        ["Assets", Store.assets.length, "Tracked HVAC equipment", "▣"]
    ];

    const ticketStatuses = ["Open", "Assigned", "In Progress", "Resolved", "Closed"];
    const ticketCounts = ticketStatuses.map(status => ({
        label: status,
        count: Store.tickets.filter(ticket => ticket.status === status).length
    }));
    const ticketChart = UI.verticalBarChart(
        ticketCounts.map(item => ({ label: item.label, value: item.count })),
        {
            title: "Service tickets by status",
            ariaLabel: `Bar chart showing ${Store.tickets.length} tickets grouped by status`,
            valueSuffix: "tickets"
        }
    );
    const vendorChart = UI.horizontalBarChart(
        vendors.map(vendor => ({
            label: vendor.name,
            value: Math.min(100, Math.max(0, parseInt(vendor.progress, 10) || 0))
        })),
        {
            title: "Vendor rollout progress",
            ariaLabel: "Horizontal bar chart showing vendor rollout progress",
            maxValue: 100,
            tickStep: 25,
            valueSuffix: "%"
        }
    );

    const recentActivity = Store.auditLogs.slice(0, 4).map(log => {
        const outcomeClass = log.outcome === "Success"
            ? "badge-success"
            : log.outcome === "Warning" ? "badge-warning" : "badge-default";
        return [
            `<b>${log.action}</b><br><small>${log.entity}</small>`,
            log.actor,
            log.time,
            `<span class="badge ${outcomeClass}">${log.outcome}</span>`
        ];
    });
    const plural = (n, word) => `${n} ${word}${n === 1 ? "" : "s"}`;
    const missingSerials = Store.assets.filter(a => !a.serial).length;
    const pendingDuplicates = Store.duplicateCandidates.filter(d => d.status === "Pending Review").length;
    const unclaimed = Store.tickets.filter(t => t.status !== "Closed" && !t.ownerCoordinatorId).length;
    const breaches = Store.tickets.filter(t => t.slaState === "Breached" && !["Resolved", "Closed"].includes(t.status)).length;
    const qualitySummary = [
        ["Missing Serial Numbers", `${plural(missingSerials, "asset")} without a serial number`, missingSerials ? "amber" : "green"],
        ["Duplicate Candidates", `${pendingDuplicates} awaiting review`, pendingDuplicates ? "blue" : "green"],
        ["Unclaimed Tickets", `${plural(unclaimed, "open ticket")} with no coordinator`, unclaimed ? "amber" : "green"],
        ["Active SLA Breaches", `${plural(breaches, "open ticket")} past the resolution deadline`, breaches ? "red" : "green"]
    ];

    const esc = value => String(value ?? "").replace(/[&<>"']/g, c => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;" }[c]));
    const phaseGroups = [
        ["Phase 1 — Coexist & Import", Store.vendors.filter(v => !v.phase1Approved && !v.fullyUnified), "Active Coexistence"],
        ["Phase 2 — Cutover Planning", Store.vendors.filter(v => v.phase1Approved && !v.fullyUnified), "In Progress"],
        ["Fully Unified", Store.vendors.filter(v => v.fullyUnified), "Completed"]
    ];

    return `
        <div class="dashboard-heading">
            <div>
                <h1>Group overview</h1>
                <p>Platform-wide customer, asset, vendor, and service activity.</p>
            </div>
        </div>

        ${UI.kpis(kpiItems)}

        <div class="grid two-col dashboard-panels">
            <article class="card">
                <div class="card-title">
                    <div>
                        <h3>Service ticket status</h3>
                        <p>Current workload across ${Store.tickets.length} tickets.</p>
                    </div>
                    <a href="#tickets">All tickets</a>
                </div>
                <div class="dashboard-chart-frame">${ticketChart}</div>
            </article>

            <article class="card">
                <div class="card-title">
                    <div>
                        <h3>Vendor rollout progress</h3>
                        <p>Reported onboarding and migration completion.</p>
                    </div>
                    <a href="#vendors">All vendors</a>
                </div>
                <div class="dashboard-chart-frame">${vendorChart}</div>
            </article>
        </div>

        <article class="card dashboard-activity">
            <div class="card-title">
                <div>
                    <h3>Recent activity</h3>
                    <p>Latest recorded changes across the platform.</p>
                </div>
                <a href="#audit">Audit log</a>
            </div>
            ${UI.table(["Activity", "Performed by", "Time", "Result"], recentActivity)}
        </article>

        <div class="grid two-col dashboard-panels" style="margin-top: 20px;">
            <article class="card">
                <div class="card-title">
                    <div>
                        <h3>Data quality & operations</h3>
                        <p>Items requiring platform-wide review.</p>
                    </div>
                    <a href="#" onclick="App.navigate('duplicates'); return false;">Review queue</a>
                </div>
                <div class="list">
                    ${qualitySummary.map(q => `
                        <div class="list-row">
                            <div>
                                <b>${q[0]}</b>
                                <small>${q[1]}</small>
                            </div>
                            ${UI.badge(q[2] === "red" ? "Critical" : q[2] === "amber" ? "Attention" : q[2] === "blue" ? "Pending" : "Clear")}
                        </div>
                    `).join("")}
                </div>
            </article>

            <article class="card">
                <div class="card-title">
                    <div>
                        <h3>Vendor unification phases</h3>
                        <p>Current coexistence and migration progress by vendor.</p>
                    </div>
                    <a href="#vendors">All vendors</a>
                </div>
                <div class="callout info" style="margin-bottom: 12px;">
                    <strong>Phase 1 Strategy Active:</strong> Vendors continue daily work in local systems while customer and asset records are unified in the platform.
                </div>
                <div class="list">
                    ${phaseGroups.map(([title, phaseVendors, badge]) => `
                        <div class="list-row">
                            <div>
                                <b>${title} (${phaseVendors.length})</b>
                                <small>${phaseVendors.length ? phaseVendors.map(v => `${esc(v.name)} (${esc(v.progress)} ready)`).join(", ") : "No vendors in this phase"}</small>
                            </div>
                            ${UI.badge(badge)}
                        </div>`).join("")}
                </div>
            </article>
        </div>
    `;
};
