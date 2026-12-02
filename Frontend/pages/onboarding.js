/**
 * Page: Vendor Onboarding Readiness & Checklist
 * PB-030 / US047
 *
 * Flow:
 * 1. Complete Phase 1 checklist.
 * 2. Approve Cutover through a confirmation modal.
 * 3. Phase 2 appears directly on this page.
 * 4. Complete Phase 2 checklist.
 * 5. Mark vendor as Fully Unified Vendor.
 */

(function () {
    "use strict";

    window.Pages = window.Pages || {};

    /*
     * Remove event listeners installed by an older
     * version of this onboarding file.
     */
    if (
        window.OnboardingPageController &&
        window.OnboardingPageController.abortController
    ) {
        window.OnboardingPageController
            .abortController
            .abort();
    }

    const abortController = new AbortController();

    window.OnboardingPageController = {
        abortController: abortController
    };

    const listenerOptions = {
        signal: abortController.signal
    };

    /*
     * Which vendor's checklist is currently shown.
     * Persisted across refreshes within the page session.
     */
    let selectedVendorId = null;


    /* =====================================================
       DATA HELPERS
    ===================================================== */

    function getAllVendors() {
        if (
            !window.Store ||
            !Array.isArray(window.Store.vendors)
        ) {
            return [];
        }

        return window.Store.vendors;
    }


    function getVendor() {
        const vendors = getAllVendors();

        if (vendors.length === 0) {
            return null;
        }

        const selected = vendors.find(function (vendor) {
            return vendor.id === selectedVendorId;
        });

        if (selected) {
            return selected;
        }

        /*
         * Selected vendor is missing (first load, or it was
         * removed) — fall back to the first vendor and
         * remember that choice.
         */
        selectedVendorId = vendors[0].id;
        return vendors[0];
    }


    function getAllTasks() {
        if (
            !window.Store ||
            !Array.isArray(
                window.Store.onboardingChecklists
            )
        ) {
            return [];
        }

        return window.Store.onboardingChecklists;
    }


    /**
     * Tasks for a single phase, scoped to the vendor currently
     * selected in the dropdown. Without this scoping every
     * vendor's checklist items would be mixed together.
     */
    function getPhaseTasks(phaseName) {
        const vendor = getVendor();

        if (!vendor) {
            return [];
        }

        return getAllTasks()
            .map(function (task, index) {
                return {
                    task: task,
                    storeIndex: index
                };
            })
            .filter(function (item) {
                return (
                    item.task.vendorId === vendor.id &&
                    item.task.phase === phaseName
                );
            });
    }


    /**
     * Per-entity import/duplicate status for the given vendor, used to
     * explain WHY an automatic checklist item (imports_staged,
     * duplicates_resolved, registry_committed, quality_95) is still
     * pending — otherwise those items just say "Pending" with no way
     * to tell what is actually blocking them.
     */
    const REQUIRED_IMPORT_TYPES = ["Customers", "Sites", "Assets"];
    // Sites and Assets are optional — a vendor only has to finish them if they
    // actually started (matches the backend's RefreshAutomaticMilestonesAsync).
    const OPTIONAL_IMPORT_TYPES = new Set(["Sites", "Assets"]);
    const STAGED_STATUSES = new Set(["Mapped", "Validated", "Duplicate Review", "Committed"]);

    function getVendorImportBreakdown(vendor) {
        const jobs = (
            window.Store &&
            Array.isArray(window.Store.importJobs)
        )
            ? window.Store.importJobs.filter(function (job) {
                return job.vendor === vendor.name;
            })
            : [];

        const perType = REQUIRED_IMPORT_TYPES.map(function (type) {
            // window.Store.importJobs comes from GET /imports, which the backend
            // returns newest-first (OrderByDescending(CreatedAt)) — so the latest
            // job for this type is the FIRST match, not the last.
            const latest = jobs
                .filter(function (job) {
                    return job.entity === type;
                })[0] || null;

            return {
                type: type,
                job: latest,
                staged: Boolean(latest) && STAGED_STATUSES.has(latest.status),
                committed: Boolean(latest) && latest.status === "Committed",
                skippedOptional: !latest && OPTIONAL_IMPORT_TYPES.has(type)
            };
        });

        const pendingDuplicates = (
            window.Store &&
            Array.isArray(window.Store.duplicateCandidates)
        )
            ? window.Store.duplicateCandidates.filter(function (candidate) {
                return (
                    candidate.candidateSource === vendor.name &&
                    candidate.status === "Pending Review"
                );
            }).length
            : 0;

        return { perType: perType, pendingDuplicates: pendingDuplicates };
    }


    function renderAutomaticTaskDetail(task, vendor) {
        if (!task.automatic || task.taskCode === "vendor_profile") {
            return "";
        }

        const breakdown = getVendorImportBreakdown(vendor);

        const typeChipsHtml = breakdown.perType
            .map(function (entry) {
                const label = entry.committed
                    ? "Committed"
                    : entry.staged
                        ? "Staged, not committed"
                        : entry.job
                            ? entry.job.status
                            : entry.skippedOptional
                                ? "Not imported (optional)"
                                : "Not started";

                const color = entry.committed
                    ? "#15803d"
                    : entry.staged
                        ? "#b45309"
                        : entry.skippedOptional
                            ? "#64748b"
                            : "#b91c1c";

                const background = entry.committed
                    ? "#f0fdf4"
                    : entry.staged
                        ? "#fffbeb"
                        : entry.skippedOptional
                            ? "#f1f5f9"
                            : "#fef2f2";

                return `
                    <span
                        style="
                            display: inline-flex;
                            align-items: center;
                            gap: 4px;
                            padding: 2px 8px;
                            margin: 2px 6px 2px 0;
                            border-radius: 999px;
                            font-size: 11px;
                            font-weight: 600;
                            color: ${color};
                            background: ${background};
                        "
                    >
                        ${escapeHtml(entry.type)}: ${escapeHtml(label)}
                    </span>
                `;
            })
            .join("");

        const duplicatesHtml = task.taskCode !== "quality_95"
            ? `
                <span
                    style="
                        display: inline-flex;
                        align-items: center;
                        gap: 4px;
                        padding: 2px 8px;
                        margin: 2px 6px 2px 0;
                        border-radius: 999px;
                        font-size: 11px;
                        font-weight: 600;
                        color: ${breakdown.pendingDuplicates > 0 ? "#b91c1c" : "#15803d"};
                        background: ${breakdown.pendingDuplicates > 0 ? "#fef2f2" : "#f0fdf4"};
                    "
                >
                    ${breakdown.pendingDuplicates} duplicate(s) pending review
                </span>
            `
            : "";

        return `
            <div style="margin-top: 6px;">
                ${typeChipsHtml}
                ${duplicatesHtml}
            </div>
        `;
    }


    function getCurrentUserName() {
        if (
            window.Store &&
            window.Store.currentUser &&
            window.Store.currentUser.name
        ) {
            return window.Store.currentUser.name;
        }

        return "Current User";
    }


    function escapeHtml(value) {
        return String(
            value == null ? "" : value
        )
            .replace(/&/g, "&amp;")
            .replace(/</g, "&lt;")
            .replace(/>/g, "&gt;")
            .replace(/"/g, "&quot;")
            .replace(/'/g, "&#039;");
    }


    /* =====================================================
       APPLICATION HELPERS
    ===================================================== */

    function showToast(message, type) {
        if (
            window.App &&
            typeof window.App.toast === "function"
        ) {
            window.App.toast(message, type);
            return;
        }

        console.log(message);
    }


    /**
     * Live page refresh.
     *
     * The onboarding page replaces its own root element.
     * This does not depend on App.navigate() rerendering
     * the currently active route.
     */
    function refreshOnboardingPage() {
        const currentPage = document.getElementById(
            "onboarding-page-root"
        );

        if (
            currentPage &&
            typeof window.Pages["onboarding"] ===
                "function"
        ) {
            currentPage.outerHTML =
                window.Pages["onboarding"]();

            return;
        }

        /*
         * Fallback when the onboarding root is unavailable.
         */
        if (
            window.App &&
            typeof window.App.navigate === "function"
        ) {
            window.App.navigate("onboarding");
        }
    }


    /* =====================================================
       STATE HELPERS
    ===================================================== */

    function isFullyUnified(vendor) {
        if (!vendor) {
            return false;
        }

        return (
            vendor.fullyUnified === true ||
            vendor.phase2Approved === true ||
            vendor.phase === "Fully Unified" ||
            vendor.status ===
                "Fully Unified Vendor"
        );
    }


    function isPhase2Active(vendor) {
        if (!vendor) {
            return false;
        }

        if (isFullyUnified(vendor)) {
            return false;
        }

        return (
            vendor.phase1Approved === true ||
            vendor.phase ===
                "Phase 2 Cutover Planning" ||
            vendor.phase === "Phase 2" ||
            vendor.status === "Phase 2"
        );
    }


    /**
     * Normalizes older Store data so the page works
     * whether it contains flags, status, or phase values.
     */
    function normalizeVendorState(vendor) {
        if (!vendor) {
            return;
        }

        if (isFullyUnified(vendor)) {
            vendor.phase = "Fully Unified";
            vendor.status =
                "Fully Unified Vendor";
            vendor.progress = "100%";
            vendor.phase1Approved = true;
            vendor.phase2Approved = true;
            vendor.fullyUnified = true;

            return;
        }

        if (isPhase2Active(vendor)) {
            vendor.phase =
                "Phase 2 Cutover Planning";

            vendor.status = "Phase 2";
            vendor.phase1Approved = true;
            vendor.phase2Approved = false;
            vendor.fullyUnified = false;
        }
    }


    /* =====================================================
       MODAL HELPERS
    ===================================================== */

    function closeOnboardingModal() {
        const modal = document.getElementById(
            "onboarding-action-modal"
        );

        if (modal) {
            modal.remove();
        }
    }


    function openOnboardingModal(content) {
        closeOnboardingModal();

        const modal = document.createElement("div");

        modal.id = "onboarding-action-modal";
        modal.className =
            "onboarding-modal-backdrop";

        modal.innerHTML = `
            <div
                class="onboarding-modal"
                role="dialog"
                aria-modal="true"
            >
                ${content}
            </div>
        `;

        document.body.appendChild(modal);
    }


    /* =====================================================
       PHASE 1 CHECKLIST
    ===================================================== */

    async function updatePhase1Task(
        taskIndex,
        completed
    ) {
        const vendor = getVendor();
        const tasks = getAllTasks();
        const task = tasks[taskIndex];

        if (!vendor) {
            showToast(
                "Vendor not found",
                "error"
            );

            return;
        }

        if (!task) {
            showToast(
                "Checklist item not found",
                "error"
            );

            return;
        }

        if (task.phase !== "Phase 1") {
            showToast(
                "Invalid Phase 1 checklist item",
                "error"
            );

            return;
        }

        if (
            isPhase2Active(vendor) ||
            isFullyUnified(vendor)
        ) {
            showToast(
                "Phase 1 has already been approved"
            );

            refreshOnboardingPage();
            return;
        }

        task.completed = Boolean(completed);

        if (task.completed) {
            task.by = getCurrentUserName();

            task.completedAt =
                new Date().toISOString();
        } else {
            task.by = "";
            task.completedAt = null;
        }

        try {
            await HvacApi.updateOnboarding(task.dbId, { isCompleted: task.completed, completedByUserId: Auth.getCurrentUser()?.id || null });
            await Store.loadFromApi();
        } catch (error) {
            showToast(error.message || "Could not update checklist item", "error");
            return;
        }

        /*
         * Refresh first so the button becomes enabled
         * immediately after the final item is checked.
         */
        refreshOnboardingPage();

        showToast(
            task.completed
                ? "Checklist item completed"
                : "Checklist item marked as pending"
        );
    }


    /* =====================================================
       PHASE 1 CUTOVER APPROVAL
    ===================================================== */

    function openCutoverApprovalModal() {
        const vendor = getVendor();

        const phase1Tasks =
            getPhaseTasks("Phase 1");

        const pendingTasks =
            phase1Tasks.filter(
                function (item) {
                    return !item.task.completed;
                }
            );

        if (!vendor) {
            showToast(
                "Vendor not found",
                "error"
            );

            return;
        }

        if (isFullyUnified(vendor)) {
            showToast(
                vendor.name +
                " is already a Fully Unified Vendor"
            );

            return;
        }

        if (isPhase2Active(vendor)) {
            showToast(
                "Phase 1 is already approved"
            );

            refreshOnboardingPage();
            return;
        }

        if (phase1Tasks.length === 0) {
            showToast(
                "No Phase 1 checklist items configured",
                "error"
            );

            return;
        }

        if (pendingTasks.length > 0) {
            showToast(
                "Complete " +
                pendingTasks.length +
                " Phase 1 checklist item(s) before approving cutover",
                "error"
            );

            return;
        }

        openOnboardingModal(`
            <div class="onboarding-modal-header">
                <div>
                    <h3>
                        Approve Phase 1 Cutover
                    </h3>

                    <p>
                        Confirm that
                        ${escapeHtml(vendor.name)}
                        is ready to move to Phase 2.
                    </p>
                </div>

                <button
                    id="close-onboarding-modal"
                    class="modal-close-button"
                    type="button"
                    aria-label="Close"
                >
                    &times;
                </button>
            </div>

            <div class="onboarding-modal-body">
                <div class="callout info">
                    <strong>
                        Phase 1 checklist completed.
                    </strong>

                    Approving the cutover will activate
                    the Phase 2 checklist directly on
                    this page.
                </div>

                <div class="onboarding-approval-summary">
                    <div>
                        <span>Vendor</span>

                        <strong>
                            ${escapeHtml(vendor.name)}
                        </strong>
                    </div>

                    <div>
                        <span>Current phase</span>

                        <strong>
                            Phase 1 Coexist Live
                        </strong>
                    </div>

                    <div>
                        <span>Next phase</span>

                        <strong>
                            Phase 2 Cutover Planning
                        </strong>
                    </div>
                </div>
            </div>

            <div class="onboarding-modal-actions">
                <button
                    id="cancel-cutover-approval"
                    class="btn"
                    type="button"
                >
                    Cancel
                </button>

                <button
                    id="confirm-cutover-approval"
                    class="btn primary"
                    type="button"
                >
                    Approve Cutover
                </button>
            </div>
        `);
    }


    /**
     * Prompt for the approved cutover date before completing the
     * "cutover_approval" Phase 2 milestone — the backend rejects that
     * milestone without a date, so this collects one in a proper
     * modal instead of a browser alert/prompt.
     */
    function openCutoverDateModal(taskIndex) {
        const today = new Date()
            .toISOString()
            .slice(0, 10);

        openOnboardingModal(`
            <div class="onboarding-modal-header">
                <div>
                    <h3>
                        Record Cutover Date
                    </h3>

                    <p>
                        Enter the approved cutover date to
                        complete this milestone.
                    </p>
                </div>

                <button
                    id="close-onboarding-modal"
                    class="modal-close-button"
                    type="button"
                    aria-label="Close"
                >
                    &times;
                </button>
            </div>

            <div class="onboarding-modal-body">
                <div class="field">
                    <label for="cutoverDateInput">
                        Cutover Date
                    </label>

                    <input
                        id="cutoverDateInput"
                        type="date"
                        value="${escapeHtml(today)}"
                    >

                    <small
                        style="
                            display: block;
                            margin-top: 6px;
                            color: #64748b;
                        "
                    >
                        Defaults to today — adjust it to the
                        actual approved date if different.
                    </small>
                </div>
            </div>

            <div class="onboarding-modal-actions">
                <button
                    id="cancel-cutover-date"
                    class="btn"
                    type="button"
                >
                    Cancel
                </button>

                <button
                    id="confirm-cutover-date"
                    class="btn primary"
                    type="button"
                    data-task-index="${taskIndex}"
                >
                    Approve
                </button>
            </div>
        `);
    }


    async function approvePhase1Cutover() {
        const vendor = getVendor();

        const phase1Tasks =
            getPhaseTasks("Phase 1");

        const pendingTasks =
            phase1Tasks.filter(
                function (item) {
                    return !item.task.completed;
                }
            );

        if (!vendor) {
            closeOnboardingModal();

            showToast(
                "Vendor not found",
                "error"
            );

            return;
        }

        if (
            phase1Tasks.length === 0 ||
            pendingTasks.length > 0
        ) {
            closeOnboardingModal();

            showToast(
                "Complete all Phase 1 checklist items before approving cutover",
                "error"
            );

            refreshOnboardingPage();
            return;
        }

        try {
            await HvacApi.approveOnboardingPhase1(
                vendor.dbId,
                Auth.getCurrentUser()?.id
            );
            await Store.loadFromApi();
        } catch (error) {
            closeOnboardingModal();

            showToast(error.message || "Could not approve cutover", "error");

            refreshOnboardingPage();
            return;
        }

        closeOnboardingModal();

        /*
         * Immediately display Phase 2.
         */
        refreshOnboardingPage();

        showToast(
            "Cutover approved. Phase 2 is now active."
        );
    }


    /* =====================================================
       PHASE 2 INLINE CHECKLIST
    ===================================================== */

    async function updatePhase2Task(
        taskIndex,
        completed,
        cutoverDate
    ) {
        const vendor = getVendor();
        const tasks = getAllTasks();
        const task = tasks[taskIndex];

        if (!vendor) {
            showToast(
                "Vendor not found",
                "error"
            );

            return;
        }

        if (!isPhase2Active(vendor)) {
            showToast(
                "Approve Phase 1 before updating Phase 2",
                "error"
            );

            refreshOnboardingPage();
            return;
        }

        if (isFullyUnified(vendor)) {
            showToast(
                "This vendor is already fully unified"
            );

            refreshOnboardingPage();
            return;
        }

        if (!task) {
            showToast(
                "Phase 2 checklist item not found",
                "error"
            );

            return;
        }

        if (task.phase !== "Phase 2") {
            showToast(
                "Invalid Phase 2 checklist item",
                "error"
            );

            return;
        }

        if (
            task.taskCode === "cutover_approval" &&
            completed &&
            !cutoverDate
        ) {
            showToast(
                "A cutover date is required to approve this milestone",
                "error"
            );

            refreshOnboardingPage();
            return;
        }

        task.completed = Boolean(completed);

        if (task.completed) {
            task.by = getCurrentUserName();

            task.completedAt =
                new Date().toISOString();
        } else {
            task.by = "";
            task.completedAt = null;
        }

        try {
            await HvacApi.updateOnboarding(task.dbId, { isCompleted: task.completed, completedByUserId: Auth.getCurrentUser()?.id || null, cutoverDate: cutoverDate });
            await Store.loadFromApi();
        } catch (error) {
            showToast(error.message || "Could not update checklist item", "error");
            refreshOnboardingPage();
            return;
        }

        const phase2Tasks =
            getPhaseTasks("Phase 2");

        const completedCount =
            phase2Tasks.filter(
                function (item) {
                    return Boolean(
                        item.task.completed
                    );
                }
            ).length;

        const percentage =
            phase2Tasks.length > 0
                ? Math.round(
                    (
                        completedCount /
                        phase2Tasks.length
                    ) * 100
                )
                : 0;

        vendor.progress =
            percentage + "%";

        /*
         * Updates item status, count, readiness score,
         * and the Fully Unified button immediately.
         */
        refreshOnboardingPage();

        showToast(
            task.completed
                ? "Phase 2 checklist item completed"
                : "Phase 2 checklist item marked as pending"
        );
    }


    async function completePhase2Cutover() {
        const vendor = getVendor();

        const phase2Tasks =
            getPhaseTasks("Phase 2");

        const pendingTasks =
            phase2Tasks.filter(
                function (item) {
                    return !item.task.completed;
                }
            );

        if (!vendor) {
            showToast(
                "Vendor not found",
                "error"
            );

            return;
        }

        if (!isPhase2Active(vendor)) {
            showToast(
                "Phase 1 cutover must be approved first",
                "error"
            );

            return;
        }

        if (isFullyUnified(vendor)) {
            showToast(
                vendor.name +
                " is already a Fully Unified Vendor"
            );

            return;
        }

        if (phase2Tasks.length === 0) {
            showToast(
                "No Phase 2 checklist items configured",
                "error"
            );

            return;
        }

        if (pendingTasks.length > 0) {
            showToast(
                "Complete " +
                pendingTasks.length +
                " Phase 2 checklist item(s) first",
                "error"
            );

            return;
        }

        try {
            await HvacApi.completeOnboarding(
                vendor.dbId,
                Auth.getCurrentUser()?.id
            );
            await Store.loadFromApi();
        } catch (error) {
            showToast(error.message || "Could not complete cutover", "error");

            refreshOnboardingPage();
            return;
        }

        /*
         * Immediately display the Fully Unified state.
         */
        refreshOnboardingPage();

        showToast(
            vendor.name +
            " is now a Fully Unified Vendor"
        );
    }


    /* =====================================================
       LIVE EVENT LISTENERS
    ===================================================== */

    document.addEventListener(
        "click",
        function (event) {
            const target = event.target;

            if (!(target instanceof Element)) {
                return;
            }


            const approveButton =
                target.closest(
                    "#approve-cutover-button"
                );

            if (approveButton) {
                event.preventDefault();

                if (!approveButton.disabled) {
                    openCutoverApprovalModal();
                }

                return;
            }


            const confirmApprovalButton =
                target.closest(
                    "#confirm-cutover-approval"
                );

            if (confirmApprovalButton) {
                event.preventDefault();
                approvePhase1Cutover();
                return;
            }


            const confirmCutoverDateButton =
                target.closest(
                    "#confirm-cutover-date"
                );

            if (confirmCutoverDateButton) {
                event.preventDefault();

                const taskIndex = Number(
                    confirmCutoverDateButton.dataset
                        .taskIndex
                );

                const dateInput =
                    document.getElementById(
                        "cutoverDateInput"
                    );

                const cutoverDate =
                    dateInput ? dateInput.value : "";

                if (!cutoverDate) {
                    showToast(
                        "Select a cutover date",
                        "error"
                    );

                    return;
                }

                closeOnboardingModal();

                if (Number.isInteger(taskIndex)) {
                    updatePhase2Task(
                        taskIndex,
                        true,
                        cutoverDate
                    );
                }

                return;
            }


            const completePhase2Button =
                target.closest(
                    "#complete-phase-two-button"
                );

            if (completePhase2Button) {
                event.preventDefault();

                if (!completePhase2Button.disabled) {
                    completePhase2Cutover();
                }

                return;
            }


            const downloadButton =
                target.closest(
                    "#download-readiness-button"
                );

            if (downloadButton) {
                event.preventDefault();

                showToast(
                    "Exported onboarding readiness report"
                );

                return;
            }


            const closeButton =
                target.closest(
                    [
                        "#close-onboarding-modal",
                        "#cancel-cutover-approval",
                        "#cancel-cutover-date"
                    ].join(",")
                );

            if (closeButton) {
                event.preventDefault();
                closeOnboardingModal();
                return;
            }


            const modal = document.getElementById(
                "onboarding-action-modal"
            );

            if (
                modal &&
                target === modal
            ) {
                closeOnboardingModal();
            }
        },
        listenerOptions
    );


    document.addEventListener(
        "change",
        function (event) {
            const target = event.target;

            if (
                target instanceof HTMLSelectElement &&
                target.matches("#onboarding-vendor-select")
            ) {
                selectedVendorId = target.value;
                refreshOnboardingPage();
                return;
            }

            if (
                !(
                    target instanceof
                    HTMLInputElement
                )
            ) {
                return;
            }


            if (
                target.matches(
                    ".phase-one-checkbox"
                )
            ) {
                const taskIndex = Number(
                    target.dataset.taskIndex
                );

                if (Number.isInteger(taskIndex)) {
                    updatePhase1Task(
                        taskIndex,
                        target.checked
                    );
                }

                return;
            }


            if (
                target.matches(
                    ".phase-two-checkbox"
                )
            ) {
                const taskIndex = Number(
                    target.dataset.taskIndex
                );

                if (!Number.isInteger(taskIndex)) {
                    return;
                }

                const task = getAllTasks()[taskIndex];

                if (
                    target.checked &&
                    task &&
                    task.taskCode === "cutover_approval"
                ) {
                    // Hold off on checking the box until the
                    // date is confirmed in the modal.
                    target.checked = false;
                    openCutoverDateModal(taskIndex);
                    return;
                }

                updatePhase2Task(
                    taskIndex,
                    target.checked
                );
            }
        },
        listenerOptions
    );


    /* =====================================================
       PAGE RENDERER
    ===================================================== */

    window.Pages["onboarding"] = function () {
        const vendor = getVendor();

        if (!vendor) {
            return `
                <div id="onboarding-page-root">
                    <article class="card">
                        <div class="callout warning">
                            <strong>
                                No vendor selected.
                            </strong>

                            Select a vendor before
                            opening onboarding.
                        </div>
                    </article>
                </div>
            `;
        }

        normalizeVendorState(vendor);

        const phase1Tasks =
            getPhaseTasks("Phase 1");

        const phase2Tasks =
            getPhaseTasks("Phase 2");

        const phase1CompletedCount =
            phase1Tasks.filter(
                function (item) {
                    return Boolean(
                        item.task.completed
                    );
                }
            ).length;

        const phase2CompletedCount =
            phase2Tasks.filter(
                function (item) {
                    return Boolean(
                        item.task.completed
                    );
                }
            ).length;

        const phase1Complete =
            phase1Tasks.length > 0 &&
            phase1CompletedCount ===
                phase1Tasks.length;

        const phase2Complete =
            phase2Tasks.length > 0 &&
            phase2CompletedCount ===
                phase2Tasks.length;

        const vendorIsFullyUnified =
            isFullyUnified(vendor);

        const vendorIsPhase2 =
            isPhase2Active(vendor);

        const currentStatus =
            vendorIsFullyUnified
                ? "Fully Unified Vendor"
                : vendorIsPhase2
                    ? "Phase 2 Cutover Planning"
                    : (
                        vendor.phase ||
                        "Phase 1 Coexist Live"
                    );

        let readinessScore =
            vendor.progress || "Pending";

        if (vendorIsFullyUnified) {
            readinessScore = "100%";
        } else if (vendorIsPhase2) {
            readinessScore =
                phase2Tasks.length > 0
                    ? Math.round(
                        (
                            phase2CompletedCount /
                            phase2Tasks.length
                        ) * 100
                    ) + "%"
                    : "0%";
        }


        /* =============================================
           PHASE 1 CHECKLIST HTML
        ============================================= */

        let phase1ChecklistHtml = "";

        if (phase1Tasks.length === 0) {
            phase1ChecklistHtml = `
                <div class="callout warning">
                    No Phase 1 checklist items
                    are configured.
                </div>
            `;
        } else {
            phase1ChecklistHtml =
                phase1Tasks
                    .map(function (item) {
                        const task = item.task;

                        const checked =
                            task.completed
                                ? "checked"
                                : "";

                        const disabled =
                            task.automatic ||
                            vendorIsPhase2 ||
                            vendorIsFullyUnified
                                ? "disabled"
                                : "";

                        const statusColor =
                            task.completed
                                ? "#15803d"
                                : "#f59e0b";

                        const statusText =
                            task.completed
                                ? '<i class="bi bi-patch-check" aria-hidden="true"></i> Verified by ' +
                                  escapeHtml(
                                      task.by ||
                                      "Current User"
                                  )
                                : task.automatic
                                    ? "Updated automatically — see breakdown below"
                                    : "Pending sign-off";

                        const automaticDetailHtml =
                            !task.completed
                                ? renderAutomaticTaskDetail(task, vendor)
                                : "";

                        return `
                            <label class="check-row">
                                <input
                                    class="phase-one-checkbox"
                                    type="checkbox"
                                    data-task-index="${item.storeIndex}"
                                    ${checked}
                                    ${disabled}
                                >

                                <span>
                                    ${escapeHtml(task.task)}

                                    <small
                                        style="
                                            display: block;
                                            margin-top: 4px;
                                            color: ${statusColor};
                                        "
                                    >
                                        ${statusText}
                                    </small>

                                    ${automaticDetailHtml}
                                </span>
                            </label>
                        `;
                    })
                    .join("");
        }


        /* =============================================
           PHASE 2 CHECKLIST HTML
        ============================================= */

        let phase2ChecklistHtml = "";

        if (phase2Tasks.length === 0) {
            phase2ChecklistHtml = `
                <div class="callout warning">
                    No Phase 2 checklist items
                    are configured.
                </div>
            `;
        } else {
            phase2ChecklistHtml =
                phase2Tasks
                    .map(function (item) {
                        const task = item.task;

                        const checked =
                            task.completed
                                ? "checked"
                                : "";

                        const disabled =
                            task.automatic ||
                            vendorIsFullyUnified
                                ? "disabled"
                                : "";

                        const statusColor =
                            task.completed
                                ? "#15803d"
                                : "#f59e0b";

                        const statusText =
                            task.completed
                                ? '<i class="bi bi-patch-check" aria-hidden="true"></i> Verified by ' +
                                  escapeHtml(
                                      task.by ||
                                      "Current User"
                                  )
                                : task.automatic
                                    ? "Updated automatically — see breakdown below"
                                    : "Pending milestone";

                        const automaticDetailHtml =
                            !task.completed
                                ? renderAutomaticTaskDetail(task, vendor)
                                : "";

                        return `
                            <label class="check-row">
                                <input
                                    class="phase-two-checkbox"
                                    type="checkbox"
                                    data-task-index="${item.storeIndex}"
                                    ${checked}
                                    ${disabled}
                                >

                                <span>
                                    ${escapeHtml(task.task)}

                                    <small
                                        style="
                                            display: block;
                                            margin-top: 4px;
                                            color: ${statusColor};
                                        "
                                    >
                                        ${statusText}
                                    </small>

                                    ${automaticDetailHtml}
                                </span>
                            </label>
                        `;
                    })
                    .join("");
        }


        let phase2SectionHtml = "";

        if (vendorIsFullyUnified) {
            phase2SectionHtml = `
                <div class="callout success">
                    <strong>
                        <i class="bi bi-check-circle" aria-hidden="true"></i> Phase 2 completed
                    </strong>

                    All transition and cutover
                    milestones have been completed.
                </div>

                <div
                    class="list"
                    style="margin-top: 10px;"
                >
                    ${phase2ChecklistHtml}
                </div>

                <small
                    style="
                        display: block;
                        margin-top: 8px;
                        color: #15803d;
                    "
                >
                    ${phase2CompletedCount} of
                    ${phase2Tasks.length} completed
                </small>
            `;
        } else if (vendorIsPhase2) {
            phase2SectionHtml = `
                <div class="callout info">
                    <strong>
                        Phase 2 is active.
                    </strong>

                    Complete every transition and
                    cutover milestone below.
                </div>

                <div
                    class="list"
                    style="margin-top: 10px;"
                >
                    ${phase2ChecklistHtml}
                </div>

                <small
                    style="
                        display: block;
                        margin-top: 8px;
                        color: #64748b;
                    "
                >
                    ${phase2CompletedCount} of
                    ${phase2Tasks.length} completed
                </small>
            `;
        } else {
            phase2SectionHtml = `
                <div class="callout warning">
                    Phase 2 will become available
                    after Phase 1 cutover approval.
                </div>
            `;
        }


        /* =============================================
           PRIMARY BUTTON
        ============================================= */

        let primaryActionHtml = "";

        if (vendorIsFullyUnified) {
            primaryActionHtml = `
                <button
                    class="btn primary"
                    type="button"
                    disabled
                >
                    Fully Unified Vendor
                </button>
            `;
        } else if (vendorIsPhase2) {
            primaryActionHtml = `
                <button
                    id="complete-phase-two-button"
                    class="btn primary"
                    type="button"
                    ${phase2Complete ? "" : "disabled"}
                >
                    Mark as Fully Unified
                </button>
            `;
        } else {
            primaryActionHtml = `
                <button
                    id="approve-cutover-button"
                    class="btn primary"
                    type="button"
                    ${phase1Complete ? "" : "disabled"}
                >
                    Approve Cutover
                </button>
            `;
        }


        /* =============================================
           VENDOR SELECTOR
        ============================================= */

        function vendorSelectLabel(optionVendor) {
            const optionStatus =
                isFullyUnified(optionVendor)
                    ? "Fully Unified"
                    : isPhase2Active(optionVendor)
                        ? "Phase 2"
                        : "Phase 1";

            return (
                optionVendor.name +
                " — " + optionVendor.id +
                " · " + optionStatus +
                " (" + (optionVendor.progress || "0%") + ")"
            );
        }

        const vendorOptionsHtml = getAllVendors()
            .map(function (optionVendor) {
                return `
                    <option
                        value="${escapeHtml(optionVendor.id)}"
                        ${
                            optionVendor.id === vendor.id
                                ? "selected"
                                : ""
                        }
                    >
                        ${escapeHtml(vendorSelectLabel(optionVendor))}
                    </option>
                `;
            })
            .join("");


        /* =============================================
           BADGE
        ============================================= */

        let badgeHtml = "";

        if (
            window.UI &&
            typeof window.UI.badge === "function"
        ) {
            badgeHtml = window.UI.badge(
                vendorIsFullyUnified
                    ? "Fully Unified"
                    : vendorIsPhase2
                        ? "Phase 2"
                        : vendor.status
            );
        }


        /* =============================================
           PAGE OUTPUT
        ============================================= */

        return `
            <div id="onboarding-page-root">
                <style>
                    .onboarding-modal-backdrop {
                        position: fixed;
                        inset: 0;
                        z-index: 9999;
                        display: flex;
                        align-items: center;
                        justify-content: center;
                        padding: 20px;
                        background:
                            rgba(15, 23, 42, 0.55);
                    }

                    .onboarding-modal {
                        width: 100%;
                        max-width: 620px;
                        max-height: 85vh;
                        overflow-y: auto;
                        border-radius: 10px;
                        background: #ffffff;
                        box-shadow:
                            0 20px 35px
                            rgba(15, 23, 42, 0.2);
                    }

                    .onboarding-modal-header {
                        display: flex;
                        align-items: flex-start;
                        justify-content: space-between;
                        gap: 16px;
                        padding: 18px 20px;
                        border-bottom:
                            1px solid #e2e8f0;
                    }

                    .onboarding-modal-header h3 {
                        margin: 0 0 5px;
                        color: #0f172a;
                        font-size: 17px;
                    }

                    .onboarding-modal-header p {
                        margin: 0;
                        color: #64748b;
                        font-size: 12px;
                    }

                    .onboarding-modal-body {
                        padding: 20px;
                    }

                    .onboarding-modal-actions {
                        display: flex;
                        justify-content: flex-end;
                        gap: 8px;
                        padding: 14px 20px;
                        border-top:
                            1px solid #e2e8f0;
                    }

                    .modal-close-button {
                        padding: 0;
                        border: 0;
                        background: transparent;
                        color: #64748b;
                        font-size: 24px;
                        line-height: 1;
                        cursor: pointer;
                    }

                    .onboarding-approval-summary {
                        display: grid;
                        gap: 10px;
                        margin-top: 16px;
                    }

                    .onboarding-approval-summary > div {
                        display: flex;
                        justify-content:
                            space-between;
                        gap: 20px;
                        padding: 10px 0;
                        border-bottom:
                            1px solid #e2e8f0;
                        font-size: 13px;
                    }

                    .onboarding-approval-summary span {
                        color: #64748b;
                    }

                    .fully-unified-callout {
                        margin-top: 16px;
                        padding: 16px;
                        border:
                            1px solid #bbf7d0;
                        border-radius: 8px;
                        background: #f0fdf4;
                        color: #166534;
                    }

                    .fully-unified-callout strong {
                        display: block;
                        margin-bottom: 5px;
                    }

                    .btn:disabled {
                        cursor: not-allowed;
                        opacity: 0.5;
                    }

                    .onboarding-vendor-picker {
                        margin-bottom: 20px;
                        padding-bottom: 18px;
                        border-bottom: 1px solid #e2e8f0;
                    }

                    .onboarding-vendor-picker label {
                        display: flex;
                        align-items: center;
                        gap: 6px;
                        margin-bottom: 8px;
                        color: #475569;
                        font-size: 12px;
                        font-weight: 700;
                        text-transform: uppercase;
                        letter-spacing: 0.04em;
                    }

                    .onboarding-vendor-picker-field {
                        position: relative;
                        max-width: 440px;
                    }

                    .onboarding-vendor-picker-field select {
                        width: 100%;
                        appearance: none;
                        -webkit-appearance: none;
                        padding: 11px 38px 11px 14px;
                        border: 1.5px solid #cbd5e1;
                        border-radius: 8px;
                        background: #f8fafc;
                        color: #0f172a;
                        font-size: 14px;
                        font-weight: 600;
                        line-height: 1.3;
                        cursor: pointer;
                        transition:
                            border-color 0.15s ease,
                            box-shadow 0.15s ease,
                            background 0.15s ease;
                    }

                    .onboarding-vendor-picker-field select:hover {
                        border-color: #94a3b8;
                        background: #ffffff;
                    }

                    .onboarding-vendor-picker-field select:focus {
                        outline: none;
                        border-color: #2563eb;
                        background: #ffffff;
                        box-shadow: 0 0 0 3px rgba(37, 99, 235, 0.15);
                    }

                    .onboarding-vendor-picker-caret {
                        position: absolute;
                        top: 50%;
                        right: 14px;
                        transform: translateY(-50%);
                        color: #64748b;
                        font-size: 13px;
                        pointer-events: none;
                    }

                    @media (max-width: 640px) {
                        .onboarding-modal-actions {
                            flex-direction: column;
                        }

                        .onboarding-modal-actions .btn {
                            width: 100%;
                        }

                        .onboarding-approval-summary > div {
                            flex-direction: column;
                            gap: 4px;
                        }
                    }
                </style>

                <div class="tabs">
                    <a
                        class="tab"
                        href="#"
                        onclick="
                            App.navigate('imports');
                            return false;
                        "
                    >
                        Import & Mapping Wizard
                    </a>

                    <a
                        class="tab"
                        href="#"
                        onclick="
                            App.navigate('duplicates');
                            return false;
                        "
                    >
                        Duplicate Review Queue
                    </a>

                    <a
                        class="tab active"
                        href="#"
                        onclick="
                            App.navigate('onboarding');
                            return false;
                        "
                    >
                        Vendor Onboarding Readiness
                    </a>
                </div>

                <article
                    class="card"
                    style="margin-bottom: 20px;"
                >
                    <div class="onboarding-vendor-picker">
                        <label for="onboarding-vendor-select">
                            <i class="bi bi-building" aria-hidden="true"></i>
                            Select vendor
                        </label>

                        <div class="onboarding-vendor-picker-field">
                            <select id="onboarding-vendor-select">
                                ${vendorOptionsHtml}
                            </select>

                            <i
                                class="bi bi-chevron-down onboarding-vendor-picker-caret"
                                aria-hidden="true"
                            ></i>
                        </div>
                    </div>

                    <div class="card-title">
                        <div>
                            <h2>
                                ${escapeHtml(vendor.name)}
                                (${escapeHtml(vendor.id)})
                            </h2>

                            <p>
                                Current Status:
                                <b>
                                    ${escapeHtml(currentStatus)}
                                </b>

                                · Readiness Score:
                                <b>
                                    ${escapeHtml(readinessScore)}
                                </b>
                            </p>
                        </div>

                        ${badgeHtml}
                    </div>

                    <div
                        class="stepper"
                        style="margin: 16px 0;"
                    >
                        <div class="step done">
                            1 · Discovery
                        </div>

                        <div class="step done">
                            2 · Mapping
                        </div>

                        <div class="step done">
                            3 · Validation
                        </div>

                        <div class="step ${
                            vendorIsPhase2 ||
                            vendorIsFullyUnified
                                ? "done"
                                : "active"
                        }">
                            4 · Phase 1 Coexist Live
                        </div>

                        <div class="step ${
                            vendorIsFullyUnified
                                ? "done"
                                : vendorIsPhase2
                                    ? "active"
                                    : ""
                        }">
                            5 · Phase 2 Cutover Planning
                        </div>

                        <div class="step ${
                            vendorIsFullyUnified
                                ? "active"
                                : ""
                        }">
                            6 · Fully Unified
                        </div>
                    </div>

                    ${
                        vendorIsFullyUnified
                            ? `
                                <div class="fully-unified-callout">
                                    <strong>
                                        <i class="bi bi-patch-check-fill" aria-hidden="true"></i> Fully Unified Vendor
                                    </strong>

                                    ${escapeHtml(vendor.name)}
                                    has completed Phase 1
                                    coexistence and Phase 2
                                    cutover.

                                    The vendor is now fully
                                    operating through HVAC Connect.
                                </div>
                            `
                            : vendorIsPhase2
                                ? `
                                    <div class="callout info">
                                        <strong>
                                            Phase 2 Cutover Planning Active:
                                        </strong>

                                        Phase 1 has been approved.
                                        Complete the Phase 2
                                        checklist to make the
                                        vendor a Fully Unified
                                        Vendor.
                                    </div>
                                `
                                : `
                                    <div class="callout info">
                                        <strong>
                                            Phase 1 Coexistence Active:
                                        </strong>

                                        Local field teams and office
                                        staff continue running daily
                                        operations in Pacific Climate's
                                        legacy software.

                                        Customer and asset data is
                                        consolidated into HVAC Connect
                                        without business disruption.
                                    </div>
                                `
                    }

                    <div
                        class="grid two-col"
                        style="margin-top: 20px;"
                    >
                        <div>
                            <h3
                                style="
                                    font-size: 14px;
                                    font-weight: 700;
                                    margin-bottom: 8px;
                                "
                            >
                                Phase 1: Coexist & Ingestion Checklist
                            </h3>

                            <div class="list">
                                ${phase1ChecklistHtml}
                            </div>

                            <small
                                style="
                                    display: block;
                                    margin-top: 8px;
                                    color: #64748b;
                                "
                            >
                                ${phase1CompletedCount} of
                                ${phase1Tasks.length} completed
                            </small>
                        </div>

                        <div>
                            <h3
                                style="
                                    font-size: 14px;
                                    font-weight: 700;
                                    margin-bottom: 8px;
                                "
                            >
                                Phase 2: Transition & Cutover Readiness
                            </h3>

                            ${phase2SectionHtml}
                        </div>
                    </div>

                    <div
                        style="
                            display: flex;
                            justify-content: flex-end;
                            gap: 8px;
                            margin-top: 20px;
                            border-top:
                                1px solid #e2e8f0;
                            padding-top: 14px;
                        "
                    >
                        <button
                            id="download-readiness-button"
                            class="btn"
                            type="button"
                        >
                            Download Readiness PDF
                        </button>

                        ${primaryActionHtml}
                    </div>
                </article>
            </div>
        `;
    };
})();
