/**
 * Page: Super Admin Group Dashboard (PB-003 / US003)
 */
window.Pages = window.Pages || {};

window.Pages["dashboard"] = function() {
    const kpiItems = [
        ["Acquired Vendors", Store.vendors.length, "Across platform portfolio", "▤"],
        ["Canonical Customers", Store.customers.length, "Unified group identities", "♧"],
        ["Customer Locations", Store.locations.length, "Active commercial sites", "⌖"],
        ["Registered Assets", Store.assets.length, "Commercial HVAC units", "▣"]
    ];

    const vendorRows = Store.vendors.map(c => [
        `<b>${c.name}</b><br><small style="color:#64748b">${c.id}</small>`,
        c.region,
        UI.badge(c.status),
        c.phase,
        UI.progress(c.progress)
    ]);

    const plural = (n, word) => `${n} ${word}${n === 1 ? "" : "s"}`;
    const missingSerials = Store.assets.filter(a => !a.serial).length;
    const pendingDuplicates = Store.duplicateCandidates.filter(d => d.status === 'Pending Review').length;
    const unclaimed = Store.tickets.filter(t => t.status !== "Closed" && !t.ownerCoordinatorId).length;
    const breaches = Store.tickets.filter(t => t.slaState === 'Breached' && !["Resolved", "Closed"].includes(t.status)).length;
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
        ${UI.kpis(kpiItems)}

        <div class="grid two-col" style="margin-top: 20px;">
            <article class="card">
                <div class="card-title">
                    <div>
                        <h3>Acquisition Vendor Portfolio</h3>
                        <p>Onboarding progress and operational status by regional vendor.</p>
                    </div>
                    <a href="#" onclick="App.navigate('vendors'); return false;">View all</a>
                </div>
                ${UI.table(["Vendor", "Region", "Status", "Onboarding Phase", "Readiness"], vendorRows)}
            </article>

            <article class="card">
                <div class="card-title">
                    <div>
                        <h3>Data Quality & Risk Snapshot</h3>
                        <p>Key integrity issues requiring administrative review.</p>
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
                            ${UI.badge(q[2] === 'red' ? 'Critical' : q[2] === 'amber' ? 'Attention' : q[2] === 'blue' ? 'Pending' : 'Clear')}
                        </div>
                    `).join("")}
                </div>
            </article>
        </div>

        <div class="grid two-col" style="margin-top: 20px;">
            

            <article class="card">
                <div class="card-title">
                    <div>
                        <h3>Two-Phase Onboarding Milestones</h3>
                        <p>Phase 1 (Coexist & Import) vs Phase 2 (Cutover)</p>
                    </div>
                    <a href="#" onclick="App.navigate('onboarding'); return false;">Checklists</a>
                </div>
                <div class="callout info" style="margin-bottom: 12px;">
                    <strong>Phase 1 Strategy Active:</strong> Vendors continue daily work in local systems while customer/asset records are unified in platform.
                </div>
                <div class="list">
                    ${phaseGroups.map(([title, vendors, badge]) => `
                        <div class="list-row">
                            <div>
                                <b>${title} (${vendors.length})</b>
                                <small>${vendors.length ? vendors.map(v => `${esc(v.name)} (${esc(v.progress)} ready)`).join(", ") : "No vendors in this phase"}</small>
                            </div>
                            ${UI.badge(badge)}
                        </div>`).join("")}
                </div>
            </article>
        </div>
    `;
};
