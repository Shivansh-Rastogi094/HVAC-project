/**
 * Builds the real "Differences Found" list for a duplicate candidate by
 * actually comparing the imported fields against the existing record,
 * instead of the fixed four lines this page used to always show.
 */
function buildDuplicateDifferences(candidate) {
    const normalize = value => String(value || "").trim().toLowerCase();

    const differences = [];

    const candidateName = normalize(candidate.candidateName);
    const existingName = normalize(candidate.existingName);
    differences.push(
        candidateName && candidateName === existingName
            ? "Customer Name matches exactly"
            : "Customer Name is similar (not an exact match)"
    );

    const compareField = (label, candidateValue, existingValue) => {
        const a = normalize(candidateValue);
        const b = normalize(existingValue);

        if (!a && !b) return `${label} not recorded on either record`;
        if (!a || !b) return `${label} is missing from one record`;
        return a === b ? `${label} matches` : `${label} differs`;
    };

    differences.push(compareField("Email Address", candidate.candidateEmail, candidate.existingEmail));
    differences.push(compareField("Address", candidate.candidateAddress, candidate.existingAddress));

    const existingAccountNumbers = (candidate.existingAccounts || [])
        .map(entry => normalize(String(entry).split(":").slice(1).join(":")));

    const candidateAccountNo = normalize(candidate.candidateAccountNo);

    if (!candidateAccountNo || existingAccountNumbers.length === 0) {
        differences.push("Account Number: no existing vendor account to compare against");
    } else if (existingAccountNumbers.includes(candidateAccountNo)) {
        differences.push("Account Number matches an existing vendor account");
    } else {
        differences.push("Account Number differs from every existing vendor account");
    }

    return differences;
}

window.Pages = window.Pages || {};
Store.selectedDuplicateTypeFilter =
    Store.selectedDuplicateTypeFilter || "all";
Store.selectedDuplicateIds =
    Store.selectedDuplicateIds || [];
Store.duplicateReviewPage =
    Store.duplicateReviewPage || 1;

const DUPLICATE_REVIEW_PAGE_SIZE = 10;

/**
 * Client-side pagination for the Duplicate Review Queue — all the
 * candidates are already loaded in the Store, so this just slices the
 * (type-filtered) array rather than making another request.
 */
window.goToDuplicateReviewPage = function (page) {
    Store.duplicateReviewPage = Math.max(1, page);
    Router.loadCurrentPage();
};

/**
 * Toggles one duplicate candidate in/out of the bulk-selection set.
 */
window.toggleDuplicateSelection = function (id, checked) {
    const selected = new Set(Store.selectedDuplicateIds);
    if (checked) selected.add(id); else selected.delete(id);
    Store.selectedDuplicateIds = Array.from(selected);
    Router.loadCurrentPage();
};

/**
 * Selects or clears every candidate row currently rendered in the table
 * (i.e. under the active type filter) — read straight from the DOM
 * rather than passed through an inline attribute, since duplicate codes
 * would otherwise have to be safely escaped into an HTML attribute.
 */
window.toggleAllVisibleDuplicateSelection = function (checked) {
    const selected = new Set(Store.selectedDuplicateIds);
    document.querySelectorAll(".duplicate-row-checkbox").forEach(box => {
        const id = box.dataset.duplicateId;
        if (checked) selected.add(id); else selected.delete(id);
    });
    Store.selectedDuplicateIds = Array.from(selected);
    Router.loadCurrentPage();
};

/**
 * Applies one decision + one set of comments to every selected candidate
 * in a single action, instead of reviewing each one individually.
 */
window.applyBulkDuplicateDecision = async function () {
    const decision = document.getElementById("duplicateBulkDecision")?.value;
    const notes = document.getElementById("duplicateBulkNotes")?.value?.trim();
    const ids = Store.selectedDuplicateIds || [];

    const messageBox = document.getElementById("duplicateBulkMessage");
    const showBulkMessage = (message, type) => {
        if (!messageBox) return;
        messageBox.className = "duplicate-bulk-message is-visible " + (type === "success" ? "is-success" : "is-error");
        messageBox.textContent = message;
    };

    if (ids.length === 0) {
        showBulkMessage("Select at least one duplicate to apply a bulk decision.", "error");
        return;
    }
    if (!decision) {
        showBulkMessage("Select a decision to apply to the selected duplicates.", "error");
        return;
    }
    if (!notes) {
        showBulkMessage("Review comments are required for a bulk decision.", "error");
        return;
    }

    const button = document.getElementById("duplicateBulkApplyButton");
    if (button) { button.disabled = true; button.textContent = "Applying…"; }

    let result;
    try {
        result = await Store.resolveDuplicatesBulk(ids, decision, notes);
    } catch (error) {
        showBulkMessage(error.message || "Could not apply the bulk decision.", "error");
        if (button) { button.disabled = false; button.textContent = "Apply to Selected"; }
        return;
    }

    Store.selectedDuplicateIds = [];

    if (result.failures.length === 0) {
        showBulkMessage(result.succeeded + " duplicate(s) updated successfully.", "success");
    } else {
        showBulkMessage(
            result.succeeded + " updated, " + result.failures.length + " failed: " +
            result.failures.map(f => f.message).join("; "),
            "error"
        );
    }

    setTimeout(() => Router.loadCurrentPage(), 900);
};

/**
 * Opens the single-record review (imported vs. existing comparison,
 * differences, decision + comments) as a modal instead of a card that
 * pushed the whole page down below the table.
 */
window.openDuplicateReviewModal = function (id) {
    const candidate = (Store.duplicateCandidates || []).find(x => x.id === id);
    const modal = document.getElementById("modalContainer");

    if (!candidate || !modal) {
        return;
    }

    modal.innerHTML = `
        <div class="modal-overlay">
            <div class="modal large">
                <div class="modal-header">
                    <h2>Duplicate Record Review</h2>
                    <button class="close-btn" type="button" aria-label="Close" onclick="App.closeModal()">
                        <i class="bi bi-x-lg" aria-hidden="true"></i>
                    </button>
                </div>

                <div class="modal-body">
                    <p style="font-size:13px;color:#64748b;margin:-6px 0 14px;">
                        Compare imported data with existing system data.
                    </p>

                    <div class="compare-container">
                        <div class="compare-box">
                            <h4>Imported Record</h4>

                            <div class="compare-field">
                                <small>Name</small>
                                <b>${candidate.candidateName}</b>
                            </div>

                            <div class="compare-field">
                                <small>Email</small>
                                <span>${candidate.candidateEmail || "Not recorded"}</span>
                            </div>

                            <div class="compare-field">
                                <small>Address</small>
                                <span>${candidate.candidateAddress || "Not recorded"}</span>
                            </div>

                            <div class="compare-field">
                                <small>Account Number</small>
                                <code>${candidate.candidateAccountNo || "Not recorded"}</code>
                            </div>
                        </div>

                        <div class="compare-box">
                            <h4>Existing Record</h4>

                            <div class="compare-field">
                                <small>Name</small>
                                <b>${candidate.existingName}</b>
                            </div>

                            <div class="compare-field">
                                <small>Email</small>
                                <span>${candidate.existingEmail || "Not recorded"}</span>
                            </div>

                            <div class="compare-field">
                                <small>Address</small>
                                <span>${candidate.existingAddress || "Not recorded"}</span>
                            </div>

                            <div class="compare-field">
                                <small>Vendor Accounts On File</small>
                                ${candidate.existingAccounts && candidate.existingAccounts.length > 0
                                    ? candidate.existingAccounts.map(a => `<code style="display:block;">${a}</code>`).join("")
                                    : `<span>No vendor account linked to this customer yet</span>`
                                }
                            </div>
                        </div>
                    </div>

                    <div class="callout info" style="margin-top:16px;">
                        <b>Differences Found</b>

                        <ul style="margin-top:8px;">
                            ${buildDuplicateDifferences(candidate).map(line => `<li>${line}</li>`).join("")}
                        </ul>
                    </div>

                    <div
                        id="duplicateReviewMessage"
                        style="
                            display:none;
                            margin-top:16px;
                            padding:12px;
                            border-radius:8px;
                            border:1px solid #fecaca;
                            background:#fef2f2;
                            color:#b91c1c;
                            font-weight:500;
                        "
                    ></div>

                    <div class="field" style="margin-top:16px;">
                        <label>
                            Decision
                            <span style="color:red">*</span>
                        </label>

                        <select id="duplicateDecision">
                            <option value="">Select Decision</option>
                            <option value="merge">Merge With Existing Record</option>
                            <option value="new">Create New Record</option>
                            <option value="skip">Skip Import</option>
                        </select>
                    </div>

                    <div class="field" style="margin-top:16px;">
                        <label>
                            Review Comments
                            <span style="color:red">*</span>
                        </label>

                        <textarea
                            id="duplicateDecisionNotes"
                            rows="4"
                            placeholder="Enter review comments"
                        ></textarea>
                    </div>
                </div>

                <div class="modal-footer">
                    <button class="btn" type="button" onclick="App.closeModal()">Cancel</button>
                    <button class="btn primary" type="button" onclick="saveDuplicateDecision('${candidate.id}')">Save Decision</button>
                </div>
            </div>
        </div>
    `;

    modal.style.display = "flex";
};

window.Pages["duplicates"] = function () {

    const allCandidates = Store.duplicateCandidates || [];

    const typeFilter = Store.selectedDuplicateTypeFilter;

    const candidates = typeFilter === "all"
        ? allCandidates
        : allCandidates.filter(c => c.entityType === typeFilter);

    const totalPages = Math.max(1, Math.ceil(candidates.length / DUPLICATE_REVIEW_PAGE_SIZE));
    if (Store.duplicateReviewPage > totalPages) Store.duplicateReviewPage = totalPages;
    if (Store.duplicateReviewPage < 1) Store.duplicateReviewPage = 1;
    const pageStart = (Store.duplicateReviewPage - 1) * DUPLICATE_REVIEW_PAGE_SIZE;
    const pagedCandidates = candidates.slice(pageStart, pageStart + DUPLICATE_REVIEW_PAGE_SIZE);

    const typeCounts = allCandidates.reduce((counts, c) => {
        counts[c.entityType] = (counts[c.entityType] || 0) + 1;
        return counts;
    }, {});

    const typeOptions = [
        ["all", `All Types (${allCandidates.length})`],
        ["Customers", `Customers (${typeCounts["Customers"] || 0})`],
        ["Sites", `Sites (${typeCounts["Sites"] || 0})`],
        ["Assets", `Assets (${typeCounts["Assets"] || 0})`]
    ];

    // Real totals from the imports this user can see, instead of
    // the fixed placeholder numbers this page used to show.
    const importJobs = Store.importJobs || [];
    const totalImportedRecords = importJobs.reduce((sum, j) => sum + (Number(j.totalRows) || 0), 0);
    const validRecords = importJobs.reduce((sum, j) => sum + (Number(j.validRows) || 0), 0);
    const validationErrors = importJobs.reduce((sum, j) => sum + (Number(j.errorRows) || 0), 0);

    return `
    <style>
        .duplicate-bulk-bar {
            display: flex;
            align-items: center;
            gap: 14px;
            flex-wrap: wrap;
            margin-top: 14px;
            padding: 12px 16px;
            border: 1px solid #dbeafe;
            border-radius: 10px;
            background: linear-gradient(to bottom, #f8fafc, #eff6ff);
        }

        .duplicate-bulk-select-all {
            display: flex;
            align-items: center;
            gap: 8px;
            margin: 0;
            font-size: 13px;
            font-weight: 600;
            color: #0f172a;
            cursor: pointer;
            white-space: nowrap;
        }

        .duplicate-bulk-select-all input {
            width: 16px;
            height: 16px;
            cursor: pointer;
        }

        .duplicate-bulk-visible-count {
            display: inline-flex;
            align-items: center;
            justify-content: center;
            min-width: 20px;
            height: 20px;
            padding: 0 6px;
            border-radius: 999px;
            background: #e2e8f0;
            color: #334155;
            font-size: 11px;
            font-weight: 700;
        }

        .duplicate-bulk-count {
            font-size: 12px;
            font-weight: 600;
            color: #64748b;
            padding: 4px 10px;
            border-radius: 999px;
            background: #f1f5f9;
            white-space: nowrap;
            transition: background 0.15s ease, color 0.15s ease;
        }

        .duplicate-bulk-count.is-active {
            background: #dbeafe;
            color: #1d4ed8;
        }

        .duplicate-bulk-divider {
            width: 1px;
            align-self: stretch;
            background: #e2e8f0;
        }

        .duplicate-bulk-select,
        .duplicate-bulk-notes {
            padding: 8px 12px;
            border: 1px solid #cbd5e1;
            border-radius: 7px;
            background: #ffffff;
            color: #0f172a;
            font-size: 13px;
            transition: border-color 0.15s ease, box-shadow 0.15s ease;
        }

        .duplicate-bulk-select {
            min-width: 190px;
        }

        .duplicate-bulk-notes {
            flex: 1;
            min-width: 200px;
        }

        .duplicate-bulk-select:focus,
        .duplicate-bulk-notes:focus {
            outline: none;
            border-color: #2563eb;
            box-shadow: 0 0 0 3px rgba(37, 99, 235, 0.15);
        }

        .duplicate-bulk-apply {
            display: inline-flex;
            align-items: center;
            gap: 6px;
            white-space: nowrap;
        }

        .duplicate-bulk-message {
            display: none;
            margin-top: 10px;
            padding: 10px 14px;
            border-radius: 8px;
            font-size: 13px;
            font-weight: 500;
        }

        .duplicate-bulk-message.is-visible {
            display: block;
        }

        .duplicate-bulk-message.is-success {
            background: #ecfdf5;
            border: 1px solid #bbf7d0;
            color: #15803d;
        }

        .duplicate-bulk-message.is-error {
            background: #fef2f2;
            border: 1px solid #fecaca;
            color: #b91c1c;
        }

        .duplicate-row-checkbox {
            width: 16px;
            height: 16px;
            cursor: pointer;
        }

        @media (max-width: 720px) {
            .duplicate-bulk-bar {
                flex-direction: column;
                align-items: stretch;
            }

            .duplicate-bulk-divider {
                display: none;
            }

            .duplicate-bulk-select,
            .duplicate-bulk-notes {
                min-width: 0;
                width: 100%;
            }
        }
    </style>

    <div class="tabs">
        <a class="tab"><i class="bi bi-check2" aria-hidden="true"></i> Upload</a>
        <a class="tab"><i class="bi bi-check2" aria-hidden="true"></i> Mapping</a>
        <a class="tab"><i class="bi bi-check2" aria-hidden="true"></i> Validation</a>
        <a class="tab active">Duplicate Review</a>
        <a class="tab" href="#" onclick="App.navigate('onboarding'); return false;">Completion</a>
    </div>

    <div class="callout warning">
        <strong>Duplicate Records Identified</strong><br/>
        Some imported records may already exist in HVAC Connect.
        Review each record and decide whether to merge, create as new, or skip.
    </div>

    <div style="
    display:flex;
    gap:16px;
    margin-bottom:20px;
    flex-wrap:wrap;
">

    <div class="card" style="flex:1; min-width:220px;">
        <div style="display:flex;align-items:center;gap:12px;">
            <span style="font-size:24px;"><i class="bi bi-file-earmark-text" aria-hidden="true"></i></span>
            <div>
                <h2 style="margin:0;">${totalImportedRecords}</h2>
                <small>Total Imported Records</small>
            </div>
        </div>
    </div>

    <div class="card" style="flex:1; min-width:220px;">
        <div style="display:flex;align-items:center;gap:12px;">
            <span style="font-size:24px;"><i class="bi bi-check-circle" aria-hidden="true"></i></span>
            <div>
                <h2 style="margin:0;color:#16a34a;">${validRecords}</h2>
                <small>Valid Records</small>
            </div>
        </div>
    </div>

    <div class="card" style="flex:1; min-width:220px;">
        <div style="display:flex;align-items:center;gap:12px;">
            <span style="font-size:24px;"><i class="bi bi-search" aria-hidden="true"></i></span>
            <div>
                <h2 style="margin:0;color:#d97706;">
                    ${candidates.length}
                </h2>
                <small>Duplicate Records</small>
            </div>
        </div>
    </div>

    <div class="card" style="flex:1; min-width:220px;">
        <div style="display:flex;align-items:center;gap:12px;">
            <span style="font-size:24px;"><i class="bi bi-exclamation-triangle" aria-hidden="true"></i></span>
            <div>
                <h2 style="margin:0;color:#dc2626;">${validationErrors}</h2>
                <small>Validation Errors</small>
            </div>
        </div>
    </div>

</div>

    <article class="card" style="margin-top:20px;">

        <div class="card-title">
            <div>
                <h3>Duplicate Review Queue</h3>
                <p>
                    Review imported records before completing onboarding.
                </p>
            </div>

            <div class="field" style="min-width:220px;margin:0;">
                <label for="duplicateTypeFilter" style="font-size:12px;font-weight:600;color:#64748b;">
                    Filter by type
                </label>

                <select
                    id="duplicateTypeFilter"
                    onchange="
                        Store.selectedDuplicateTypeFilter = this.value;
                        Store.duplicateReviewPage = 1;
                        Router.loadCurrentPage();
                    "
                >
                    ${typeOptions.map(([value, label]) => `
                        <option value="${value}" ${value === typeFilter ? "selected" : ""}>
                            ${label}
                        </option>
                    `).join("")}
                </select>
            </div>
        </div>

        ${candidates.length === 0 ? `
            <div class="callout info" style="margin-top:12px;">
                No ${typeFilter === "all" ? "" : typeFilter.toLowerCase() + " "}duplicate candidates pending review.
            </div>
        ` : `
            ${(() => {
                const visibleIds = pagedCandidates.map(c => c.id);
                const selectedIds = Store.selectedDuplicateIds || [];
                const selectedVisibleCount = visibleIds.filter(id => selectedIds.includes(id)).length;
                const allVisibleSelected = visibleIds.length > 0 && selectedVisibleCount === visibleIds.length;

                return `
                    <div class="duplicate-bulk-bar">
                        <label class="duplicate-bulk-select-all">
                            <input
                                type="checkbox"
                                ${allVisibleSelected ? "checked" : ""}
                                onchange="toggleAllVisibleDuplicateSelection(this.checked)"
                            >
                            Select all visible
                            <span class="duplicate-bulk-visible-count">${visibleIds.length}</span>
                        </label>

                        <span class="duplicate-bulk-count ${selectedIds.length > 0 ? "is-active" : ""}">
                            ${selectedIds.length} selected
                        </span>

                        <div class="duplicate-bulk-divider"></div>

                        <select id="duplicateBulkDecision" class="duplicate-bulk-select">
                            <option value="">Bulk decision&hellip;</option>
                            <option value="merge">Merge With Existing Record</option>
                            <option value="new">Create New Record</option>
                            <option value="skip">Skip Import</option>
                        </select>

                        <input
                            id="duplicateBulkNotes"
                            type="text"
                            class="duplicate-bulk-notes"
                            placeholder="Review comments (required)"
                        >

                        <button
                            id="duplicateBulkApplyButton"
                            class="btn primary duplicate-bulk-apply"
                            type="button"
                            ${selectedIds.length === 0 ? "disabled" : ""}
                            onclick="applyBulkDuplicateDecision()"
                        >
                            <i class="bi bi-check2-all" aria-hidden="true"></i>
                            Apply to Selected
                        </button>
                    </div>

                    <div id="duplicateBulkMessage" class="duplicate-bulk-message"></div>
                `;
            })()}

            ${UI.table(
                [
                    "",
                    "Type",
                    "Imported Record",
                    "Existing Record",
                    "Match Reason",
                    "Status",
                    "Action"
                ],
                pagedCandidates.map(c => [

                    `<input
                        type="checkbox"
                        class="duplicate-row-checkbox"
                        data-duplicate-id="${c.id}"
                        ${(Store.selectedDuplicateIds || []).includes(c.id) ? "checked" : ""}
                        onchange="toggleDuplicateSelection('${c.id}', this.checked)"
                    >`,

                    c.entityType,

                    `<b>${c.candidateName}</b>`,

                    `<b>${c.existingName}</b>`,

                    c.matchReason,

                    UI.badge(c.status),

                    `
                    <button
                        class="btn small primary"
                        onclick="openDuplicateReviewModal('${c.id}')">
                        Review
                    </button>
                    `
                ])
            )}

            <nav class="pagination" aria-label="Duplicate review pagination" style="margin-top:12px;">
                <button
                    class="btn small"
                    type="button"
                    ${Store.duplicateReviewPage <= 1 ? "disabled" : ""}
                    onclick="goToDuplicateReviewPage(${Store.duplicateReviewPage - 1})"
                >
                    Previous
                </button>

                <span aria-live="polite">
                    Page ${Store.duplicateReviewPage} of ${totalPages}
                    (${pageStart + 1}-${Math.min(pageStart + DUPLICATE_REVIEW_PAGE_SIZE, candidates.length)} of ${candidates.length})
                </span>

                <button
                    class="btn small"
                    type="button"
                    ${Store.duplicateReviewPage >= totalPages ? "disabled" : ""}
                    onclick="goToDuplicateReviewPage(${Store.duplicateReviewPage + 1})"
                >
                    Next
                </button>
            </nav>
        `}

    </article>

    `;
};


/* =========================================
   SAVE DECISION
========================================= */

window.saveDuplicateDecision = async function(id) {

    const decision =
        document.getElementById("duplicateDecision")?.value;

    const comments =
        document.getElementById("duplicateDecisionNotes")
            ?.value
            ?.trim();

    if (!decision) {

        showDuplicateMessage(
            "Please select a decision."
        );

        return;
    }

    if (!comments) {

        showDuplicateMessage(
            "Review comments are required."
        );

        return;
    }

    const record =
        Store.duplicateCandidates.find(
            x => x.id === id
        );

    if (!record) {

        showDuplicateMessage(
            "Duplicate record not found."
        );

        return;
    }

    try {
        await Store.resolveDuplicate(id, decision, comments);
    } catch (error) {
        showDuplicateMessage(error.message || "Could not save the duplicate decision.");
        return;
    }

    showDuplicateMessage(
        "Decision saved successfully.",
        "success"
    );

    setTimeout(() => {

        App.closeModal();

        Router.loadCurrentPage();

    }, 1000);
};

function showDuplicateMessage(
    message,
    type = "error"
) {

    const box =
        document.getElementById(
            "duplicateReviewMessage"
        );

    if (!box) return;

    box.style.display = "block";

    if (type === "success") {

        box.style.background = "#ecfdf5";
        box.style.border = "1px solid #bbf7d0";
        box.style.color = "#15803d";

    } else {

        box.style.background = "#fef2f2";
        box.style.border = "1px solid #fecaca";
        box.style.color = "#b91c1c";
    }

    box.innerHTML = message;
}
