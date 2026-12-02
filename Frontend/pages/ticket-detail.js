/**
 * Page: Ticket Detail, Dispatch Actions & Comment Thread (PB-007, PB-009)
 * Open with App.openTicketDetail(ticketNumber); the selected ticket is kept in Store.selectedTicketId.
 */
window.Pages = window.Pages || {};

const TicketDetail = (() => {
    const esc = value => String(value ?? "").replace(/[&<>"']/g, c => ({ "&": "&amp;", "<": "&lt;", ">": "&gt;", '"': "&quot;", "'": "&#39;" }[c]));
    const statuses = ["Open", "Assigned", "In Progress", "Resolved", "Closed"];

    /** What the signed-in user may do on this ticket (mirrors the API rules). */
    function permissions(ticket, user) {
        const role = user?.roleKey;
        const closed = ticket.status === "Closed";
        const owner = ticket.ownerCoordinatorId;
        const isOwner = owner && owner === user?.id;
        const coordinatorCanEdit = role === "coordinator" && (!owner || isOwner);
        const coordinatorCanAssign = role === "coordinator" && (!owner || isOwner);
        const assignable = ["Open", "Assigned"].includes(ticket.status);
        const next = statuses[statuses.indexOf(ticket.status) + 1];
        let nextStatus = null;
        if (!closed && next && next !== "Assigned") {
            if (role === "technician" && ticket.technicianDbId === user?.id && ["In Progress", "Resolved"].includes(next)) nextStatus = next;
            if (role === "superadmin" || coordinatorCanEdit && (next !== "Closed" || isOwner)) nextStatus = next;
            if (role === "vendoradmin" && next !== "Closed") nextStatus = next;
        }
        return {
            canClaim: !closed && !owner && (role === "coordinator" || role === "superadmin"),
            canTakeover: !closed && owner && !isOwner && role === "coordinator",
            canAssign: assignable && (role === "superadmin" || role === "vendoradmin" || coordinatorCanAssign),
            canReopen: closed && role === "enduser",
            canInternal: role !== "enduser",
            isSuperAdmin: role === "superadmin",
            nextStatus
        };
    }

    async function loadSuggestions(ticketId) {
        const select = document.getElementById("assignTechSelect");
        if (!select) return;
        try {
            const techs = await Store.getTechnicianSuggestions(ticketId);
            if (!techs.length) { select.innerHTML = `<option value="">No active technicians available</option>`; return; }
            const currentTechId = Store.tickets.find(t => t.id === ticketId)?.technicianDbId;
            // The technician already on the ticket is listed but cannot be picked again.
            const options = techs.map((t, i) => {
                const isCurrent = t.id === currentTechId;
                return `<option value="${isCurrent ? "" : t.id}" ${isCurrent ? "disabled" : ""}>${i === 0 && !isCurrent ? "★ " : ""}${esc(t.firstName)} ${esc(t.lastName)}${isCurrent ? " (currently assigned)" : ""} · ${esc(t.vendorName || "Independent")} · ${esc(t.specialisation || "General")}${t.isSpecialisationMatch ? " (best fit)" : ""} · ${t.activeJobs} active · ${esc(t.availability)}</option>`;
            });
            const selectable = techs.some(t => t.id !== currentTechId);
            select.innerHTML = (selectable ? `<option value="">Select a technician…</option>` : `<option value="">No other technicians available</option>`) + options.join("");
            const firstPick = techs.find(t => t.id !== currentTechId);
            if (firstPick) select.value = String(firstPick.id);
            const button = document.getElementById("assignTechBtn");
            const sync = () => button?.toggleAttribute("disabled", !select.value);
            select.onchange = sync; sync();
        } catch (error) {
            select.innerHTML = `<option value="">${esc(error.message || "Could not load technicians")}</option>`;
        }
    }

    async function run(action, successMessage) {
        try {
            await action();
            App.showToast(successMessage, "success");
            Router.loadCurrentPage();
        } catch (error) {
            App.showToast(error.message || "Action failed.", "error");
        }
    }

    return {
        esc, permissions, loadSuggestions,
        claim: id => run(() => Store.claimTicket(id), "Ticket claimed. You are now the owner."),
        takeover(id) {
            const reason = (document.getElementById("takeoverReason")?.value || "").trim();
            if (reason.length < 5) { App.showToast("Enter a takeover reason of at least 5 characters.", "error"); return; }
            run(() => Store.takeoverTicket(id, reason), "Ticket ownership transferred to you.");
        },
        assign(id) {
            const techId = document.getElementById("assignTechSelect")?.value;
            if (!techId) { App.showToast("Select a technician to assign.", "error"); return; }
            const ticket = Store.tickets.find(t => t.id === id);
            if (ticket && String(ticket.technicianDbId) === String(techId)) { App.showToast("That technician is already assigned to this ticket.", "error"); return; }
            run(() => Store.assignTicket(id, techId), "Technician assigned.");
        },
        advance(id, next) {
            if (next === "Resolved") { App.openResolveModal(id); return; }
            const message = (document.getElementById("updateStatusMsg")?.value || "").trim();
            if (next === "Closed") {
                const reviewed = Boolean(document.getElementById("resolutionReviewedCheck")?.checked);
                const reason = (document.getElementById("adminOverrideReason")?.value || "").trim();
                if (!reviewed) { App.showToast("Confirm that you reviewed the resolution notes before closing.", "error"); return; }
                if (Auth.getCurrentUser()?.roleKey === "superadmin" && reason.length < 5) {
                    App.showToast("Enter an administrative closure reason of at least 5 characters.", "error"); return;
                }
                run(() => Store.updateTicketStatus(id, next, message, "", {
                    resolutionReviewed: reviewed,
                    adminOverrideReason: reason
                }), "Ticket closed.");
                return;
            }
            run(() => Store.updateTicketStatus(id, next, message), `Ticket moved to ${next}.`);
        },
        reopen(id) {
            const ticket = Store.tickets.find(t => t.id === id);
            run(async () => { await HvacApi.reopenTicket(ticket.dbId, Auth.getCurrentUser()?.id); await Store.loadFromApi(); }, "Ticket reopened.");
        }
    };
})();
window.TicketDetail = TicketDetail;

window.Pages["ticket-detail"] = function () {
    const esc = TicketDetail.esc;
    const ticket = Store.tickets.find(t => t.id === Store.selectedTicketId);
    if (!ticket) {
        return `<article class="card" style="padding:24px"><h3>Ticket not found</h3>
            <p>It may not be visible to your role.</p><a href="#" onclick="App.navigate('tickets'); return false;"><i class="bi bi-arrow-left" aria-hidden="true"></i> Back to Ticket Register</a></article>`;
    }
    const user = Auth.getCurrentUser();
    const can = TicketDetail.permissions(ticket, user);
    const comments = Store.ticketComments.filter(c => c.ticketId === ticket.id);
    const statuses = ["Open", "Assigned", "In Progress", "Resolved", "Closed"];
    const currentIndex = statuses.indexOf(ticket.status);
    if (can.canAssign) setTimeout(() => TicketDetail.loadSuggestions(ticket.id), 0);

    const dispatchPanel = (can.canClaim || can.canTakeover || can.canAssign) ? `
        <div style="border-top: 1px solid #e2e8f0; padding-top: 16px; margin-bottom: 16px;">
            <h4 style="font-size: 13px; font-weight: 700; margin-bottom: 12px;">Dispatch</h4>
            ${can.canClaim ? `<button class="btn primary" onclick="TicketDetail.claim('${esc(ticket.id)}')"><i class="bi bi-hand-index-thumb" aria-hidden="true"></i> Claim Ticket</button>` : ""}
            ${can.canAssign && user.roleKey === "coordinator" && !ticket.ownerCoordinatorId ? `<p style="font-size:12px;color:#64748b;margin-top:8px"><i class="bi bi-info-circle" aria-hidden="true"></i> Assigning a technician will claim this ticket for you.</p>` : ""}
            ${can.canTakeover ? `
                <div class="field"><label>Take over from ${esc(ticket.ownerCoordinatorName)} (reason required)</label>
                    <input id="takeoverReason" placeholder="e.g. Original coordinator is off shift"></div>
                <button class="btn" style="margin-top:8px" onclick="TicketDetail.takeover('${esc(ticket.id)}')">Take Over Ticket</button>` : ""}
            ${can.canAssign ? `
                <div class="field" style="margin-top:12px"><label>${ticket.technicianDbId ? "Reassign" : "Assign"} technician (ranked by best fit, then workload)</label>
                    <select id="assignTechSelect"><option value="">Loading technicians…</option></select></div>
                <button class="btn primary" id="assignTechBtn" disabled style="margin-top:8px" onclick="TicketDetail.assign('${esc(ticket.id)}')">${ticket.technicianDbId ? "Reassign" : "Assign"} Technician</button>` : ""}
        </div>` : "";

    const statusPanel = can.nextStatus || can.canReopen ? `
        <div style="border-top: 1px solid #e2e8f0; padding-top: 16px;">
            <h4 style="font-size: 13px; font-weight: 700; margin-bottom: 12px;">Workflow</h4>
            ${can.nextStatus && can.nextStatus !== "Resolved" ? `<div class="field"><label>Activity note (optional, posted as a comment)</label>
                <input id="updateStatusMsg" placeholder="e.g. On site, starting diagnostics"></div>` : ""}
            ${can.nextStatus === "Closed" ? `
                <label style="display:flex;align-items:center;gap:8px;margin-top:12px;font-size:13px;">
                    <input type="checkbox" id="resolutionReviewedCheck"> I reviewed the technician's resolution notes.
                </label>
                ${can.isSuperAdmin ? `<div class="field" style="margin-top:10px"><label for="adminOverrideReason">Administrative override reason *</label>
                    <textarea id="adminOverrideReason" minlength="5" maxlength="500" placeholder="Explain why an administrative closure is required."></textarea></div>` : ""}` : ""}
            <div style="display:flex; gap:8px; margin-top:12px;">
                ${can.nextStatus ? `<button class="btn primary" onclick="TicketDetail.advance('${esc(ticket.id)}','${can.nextStatus}')">${can.nextStatus === "Resolved" ? "Resolve (add notes)" : `Move to ${can.nextStatus}`}</button>` : ""}
                ${can.canReopen ? `<button class="btn primary" onclick="TicketDetail.reopen('${esc(ticket.id)}')">Reopen Ticket</button>` : ""}
            </div>
        </div>` : (ticket.status === "Open" && !ticket.ownerCoordinatorId && !can.canAssign && !can.canClaim
            ? `<p style="font-size:12px;color:#64748b">Waiting for a coordinator to claim and assign a technician.</p>` : "");

    return `
        <div style="margin-bottom: 16px;">
            <a href="#" onclick="App.navigate('tickets'); return false;" style="font-size: 13px; color: var(--text-muted); text-decoration: none;"><i class="bi bi-arrow-left" aria-hidden="true"></i> Back to Ticket Register</a>
        </div>

        <div class="stepper" style="margin-bottom: 20px;">
            ${statuses.map((s, idx) => `<div class="step ${idx < currentIndex ? 'done' : idx === currentIndex ? 'active' : ''}">${idx < currentIndex ? '<i class="bi bi-check2" aria-hidden="true"></i> ' : ''}${idx + 1} · ${s}</div>`).join("")}
        </div>

        <div class="grid two-col">
            <article class="card">
                <div class="card-title">
                    <div>
                        <span style="font-size: 12px; font-weight: 700; color: #64748b;">${esc(ticket.id)} · ${esc(ticket.vendorName || "No vendor yet")}</span>
                        <h2 style="font-size: 20px; margin-top: 4px;">${esc(ticket.title)}</h2>
                    </div>
                    <div style="display: flex; gap: 6px;">${UI.badge(ticket.priority)}${UI.badge(ticket.slaState)}${UI.badge(ticket.status)}</div>
                </div>

                <div class="info-grid">
                    <div class="info-item"><small>Customer</small><strong>${esc(ticket.customerName)}</strong></div>
                    <div class="info-item"><small>Location</small><strong>${esc(ticket.locationName)}</strong></div>
                    <div class="info-item"><small>Asset Tag</small><strong>${esc(ticket.assetId) || "—"}</strong></div>
                    <div class="info-item"><small>Asset Type</small><strong>${esc(ticket.assetType) || "Not recorded"}</strong></div>
                    <div class="info-item"><small>Manufacturer / Model</small><strong>${esc(ticket.assetName)}</strong></div>
                    <div class="info-item"><small>Serial Number</small><strong>${esc(ticket.assetSerial) || "Not recorded"}</strong></div>
                    ${ticket.assetRefrigerant ? `<div class="info-item"><small>Refrigerant</small><strong>${esc(ticket.assetRefrigerant)}</strong></div>` : ""}
                    <div class="info-item"><small>Owner / Dispatcher</small><strong>${ticket.ownerCoordinatorName ? `${esc(ticket.ownerCoordinatorName)}<br><small>claimed ${esc(ticket.claimedAt)}</small>` : "Unclaimed"}</strong></div>
                    <div class="info-item"><small>Assigned Technician</small><strong>${esc(ticket.technicianName)}</strong></div>
                    <div class="info-item"><small>Resolution Due</small><strong style="color: ${ticket.slaState === 'Breached' ? '#ef4444' : ticket.slaState === 'At Risk' ? '#f59e0b' : '#15803d'}">${esc(ticket.slaDueText)}</strong></div>
                    <div class="info-item"><small>Raised By</small><strong>${esc(ticket.raisedBy)}</strong></div>
                    <div class="info-item"><small>Created</small><strong>${esc(ticket.createdAt)}</strong></div>
                </div>

                <div style="margin-bottom: 20px;">
                    <h4 style="font-size: 13px; font-weight: 700; margin-bottom: 6px;">Reported Issue</h4>
                    <p style="font-size: 13px; line-height: 1.6; color: #334155; background: #f8fafc; padding: 12px; border-radius: 4px; border: 1px solid #e2e8f0;">${esc(ticket.description)}</p>
                </div>

                ${ticket.resolutionNotes ? `
                    <div style="margin-bottom: 20px;">
                        <h4 style="font-size: 13px; font-weight: 700; margin-bottom: 6px; color: #15803d;">Resolution Notes</h4>
                        <p style="font-size: 13px; line-height: 1.6; color: #1e293b; background: #f0fdf4; padding: 12px; border-radius: 4px; border: 1px solid #bbf7d0;">${esc(ticket.resolutionNotes)}</p>
                    </div>` : ''}

                ${dispatchPanel}
                ${statusPanel}
            </article>

            <article class="card">
                <div class="card-title">
                    <div><h3>Comment Thread</h3><p>Field updates, diagnostic findings, and dispatch coordination.</p></div>
                </div>
                <div class="comment-thread" id="commentThreadBox">
                    ${comments.length === 0 ? `<div style="padding: 20px; text-align: center; color: #94a3b8; font-size: 13px;">No comments yet.</div>` :
                    comments.map(c => `
                        <div class="comment-item">
                            <div class="comment-header">
                                <span class="comment-author">${esc(c.author)}
                                    <span class="badge ${c.role === 'Technician' ? 'green' : 'blue'}" style="font-size:9px; padding:2px 5px;">${esc(c.role)}</span>
                                    <span class="badge gray" style="font-size:9px; padding:2px 5px;">${esc(c.commentType === "WorkNote" ? "Work note" : c.commentType === "UserComment" ? "Customer comment" : c.commentType || "Comment")}</span>
                                    ${c.isInternal ? '<span class="badge purple" style="font-size:9px; padding:2px 5px;">Internal Only</span>' : ''}
                                </span>
                                <span class="comment-time">${esc(c.time)}</span>
                            </div>
                            <div class="comment-body">${esc(c.text)}</div>
                        </div>`).join("")}
                </div>
                <div class="comment-box-input">
                    <label style="font-size: 12px; font-weight: 600; display: block; margin-bottom: 6px;">Add Comment</label>
                    <textarea id="newCommentText" placeholder="Post an update, diagnostic reading, or message..."></textarea>
                    <div style="display: flex; justify-content: space-between; align-items: center; margin-top: 10px;">
                        <label style="font-size:12px;color:#64748b">Purpose
                            <select id="commentTypeSelect" style="margin-left:6px">
                                <option value="UserComment">Customer comment</option>
                                <option value="WorkNote">Work note / progress update</option>
                            </select>
                        </label>
                        ${can.canInternal ? `<label style="font-size: 12px; color: #64748b; display: flex; align-items: center; gap: 6px; cursor: pointer;">
                            <input type="checkbox" id="commentInternalCheck"> Internal note (hide from customer)</label>` : "<span></span>"}
                        <button class="btn primary small" onclick="App.handleAddComment('${esc(ticket.id)}')">Post Comment</button>
                    </div>
                </div>
            </article>
        </div>
    `;
};
