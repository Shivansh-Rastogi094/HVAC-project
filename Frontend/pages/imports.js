/**
 * Page: Data Import Wizard
 * PB-006, PB-024 to PB-027 / US006
 */

window.Pages = window.Pages || {};

window.ImportWizardState = window.ImportWizardState || {
    vendorId: "",
    entity: "Customers",
    batchDescription: "",
    fileName: "",
    fileSize: 0,
    importJobId: null,
    headers: [],
    sample: {}
};

/**
 * Server-side pagination state for the "Recent Ingestion Jobs" table.
 * This is deliberately separate from Store.importJobs (which still loads
 * every job, unpaginated, for pages like Onboarding/Duplicates that need
 * the full history) — only this table's own listing is paged over the
 * wire via GET /api/imports/paged.
 */
window.ImportJobsPager = window.ImportJobsPager || {
    page: 1,
    pageSize: 5,
    rows: [],
    totalItems: 0,
    totalPages: 1,
    loaded: false,
    loading: false
};

/**
 * Converts a raw /api/imports/paged row into the same display shape
 * Store.importJobs already uses (see Store.loadFromApi in data.js), so
 * the rest of this file's job-row logic doesn't need two code paths.
 */
function mapImportJobForDisplay(job) {
    var pretty = function (value) {
        return String(value || "")
            .replace(/([a-z])([A-Z])/g, "$1 $2")
            .replaceAll("_", " ");
    };

    var dateText = function (value) {
        return value ? new Date(value).toLocaleString() : "";
    };

    return {
        dbId: job.id,
        id: job.jobCode,
        vendor: job.vendorName,
        entity: pretty(job.entityType),
        fileName: job.originalFileName || "",
        uploaded: dateText(job.createdAt),
        status: pretty(job.status),
        rows: String(job.totalRows),
        errors: String(job.errorRows),
        totalRows: job.totalRows,
        validRows: job.validRows,
        warningRows: job.warningRows,
        errorRows: job.errorRows,
        duplicateRows: job.duplicateRows
    };
}

/**
 * Fetches one page of ingestion jobs from the server and re-renders the
 * imports page once it lands (if the user is still on it).
 */
async function loadImportJobsPage(page) {
    var pager = window.ImportJobsPager;

    pager.loading = true;

    try {
        var result = await HvacApi.importsPaged(page, pager.pageSize);

        pager.rows = (result.items || []).map(mapImportJobForDisplay);
        pager.page = result.page || page;
        pager.pageSize = result.pageSize || pager.pageSize;
        pager.totalItems = result.totalItems || 0;
        pager.totalPages = result.totalPages || 1;
        pager.loaded = true;
    } catch (error) {
        showImportMessage(
            error.message || "Could not load ingestion jobs.",
            "error"
        );
    } finally {
        pager.loading = false;

        if (
            location.hash.replace(/^#/, "") === "imports" &&
            window.Router &&
            typeof window.Router.loadCurrentPage === "function"
        ) {
            window.Router.loadCurrentPage();
        }
    }
}

/**
 * Escape dynamic values before inserting them into HTML.
 */
function escapeImportHtml(value) {
    return String(value === null || value === undefined ? "" : value)
        .replace(/&/g, "&amp;")
        .replace(/</g, "&lt;")
        .replace(/>/g, "&gt;")
        .replace(/"/g, "&quot;")
        .replace(/'/g, "&#039;");
}

/**
 * Navigate through the existing application router.
 */
function navigateImportPage(pageName) {
    if (
        window.App &&
        typeof window.App.navigate === "function"
    ) {
        window.App.navigate(pageName);
        return;
    }

    console.error(
        'Unable to navigate to "' +
        pageName +
        '". App.navigate is unavailable.'
    );
}

/**
 * Inline message container used on each wizard page.
 */
function getImportMessageContainer() {
    return `
        <div
            id="importWizardMessage"
            role="alert"
            aria-live="assertive"
            aria-atomic="true"
            style="display: none;"
        ></div>
    `;
}

/**
 * Display an inline error, success, warning, or information message.
 * This function never uses window.alert().
 */
function showImportMessage(message, type) {
    var messageType = type || "error";

    var messageBox = document.getElementById(
        "importWizardMessage"
    );

    if (!messageBox) {
        var stepper = document.querySelector(".stepper");

        if (!stepper) {
            console.error(message);
            return;
        }

        messageBox = document.createElement("div");
        messageBox.id = "importWizardMessage";
        messageBox.setAttribute("role", "alert");
        messageBox.setAttribute("aria-live", "assertive");
        messageBox.setAttribute("aria-atomic", "true");

        stepper.insertAdjacentElement(
            "afterend",
            messageBox
        );
    }

    var configurations = {
        error: {
            background: "#fef2f2",
            border: "#fecaca",
            color: "#991b1b",
            icon: '<i class="bi bi-exclamation-lg" aria-hidden="true"></i>',
            title: "Unable to continue"
        },
        success: {
            background: "#f0fdf4",
            border: "#bbf7d0",
            color: "#166534",
            icon: '<i class="bi bi-check-lg" aria-hidden="true"></i>',
            title: "Success"
        },
        warning: {
            background: "#fffbeb",
            border: "#fde68a",
            color: "#92400e",
            icon: '<i class="bi bi-exclamation-lg" aria-hidden="true"></i>',
            title: "Attention required"
        },
        info: {
            background: "#eff6ff",
            border: "#bfdbfe",
            color: "#1e40af",
            icon: '<i class="bi bi-info-lg" aria-hidden="true"></i>',
            title: "Information"
        }
    };

    var configuration =
        configurations[messageType] ||
        configurations.error;

    messageBox.style.display = "flex";
    messageBox.style.alignItems = "flex-start";
    messageBox.style.justifyContent = "space-between";
    messageBox.style.gap = "12px";
    messageBox.style.marginTop = "16px";
    messageBox.style.marginBottom = "16px";
    messageBox.style.padding = "12px 14px";
    messageBox.style.borderRadius = "8px";
    messageBox.style.background =
        configuration.background;
    messageBox.style.border =
        "1px solid " + configuration.border;
    messageBox.style.color = configuration.color;
    messageBox.style.boxSizing = "border-box";
    messageBox.style.width = "100%";

    messageBox.innerHTML = `
        <div
            style="
                display: flex;
                align-items: flex-start;
                gap: 10px;
            "
        >
            <span
                aria-hidden="true"
                style="
                    display: inline-flex;
                    align-items: center;
                    justify-content: center;
                    flex: 0 0 22px;
                    width: 22px;
                    height: 22px;
                    margin-top: 1px;
                    border-radius: 50%;
                    background: ${configuration.color};
                    color: #ffffff;
                    font-size: 13px;
                    font-weight: 700;
                    line-height: 1;
                "
            >
                ${configuration.icon}
            </span>

            <div>
                <div
                    style="
                        margin-bottom: 2px;
                        font-size: 13px;
                        font-weight: 700;
                    "
                >
                    ${configuration.title}
                </div>

                <div
                    style="
                        font-size: 13px;
                        line-height: 1.5;
                    "
                >
                    ${escapeImportHtml(message)}
                </div>
            </div>
        </div>

        <button
            type="button"
            aria-label="Dismiss message"
            onclick="hideImportMessage()"
            style="
                flex: 0 0 auto;
                border: 0;
                padding: 0 4px;
                background: transparent;
                color: ${configuration.color};
                font-size: 20px;
                line-height: 1;
                cursor: pointer;
            "
        >
            &times;
        </button>
    `;

    messageBox.scrollIntoView({
        behavior: "smooth",
        block: "nearest"
    });
}

/**
 * Hide the current inline message.
 */
function hideImportMessage() {
    var messageBox = document.getElementById(
        "importWizardMessage"
    );

    if (!messageBox) {
        return;
    }

    messageBox.style.display = "none";
    messageBox.innerHTML = "";
}

/**
 * Mark a form control as invalid.
 */
function markImportFieldInvalid(field) {
    if (!field) {
        return;
    }

    field.setAttribute("aria-invalid", "true");
    field.style.borderColor = "#dc2626";
    field.style.boxShadow =
        "0 0 0 3px rgba(220, 38, 38, 0.12)";

    field.focus();
}

/**
 * Remove invalid styling from import controls.
 */
function clearImportFieldErrors() {
    var fieldIds = [
        "importVendorSelect",
        "importEntitySelect",
        "importFileInput"
    ];

    fieldIds.forEach(function (fieldId) {
        var field = document.getElementById(fieldId);

        if (!field) {
            return;
        }

        field.removeAttribute("aria-invalid");
        field.style.borderColor = "";
        field.style.boxShadow = "";
    });
}

/**
 * Build a basic fallback table if UI.table is unavailable.
 */
function buildImportFallbackTable(headers, rows) {
    var tableHeaders = headers
        .map(function (header) {
            return "<th>" +
                escapeImportHtml(header) +
                "</th>";
        })
        .join("");

    var tableRows = rows
        .map(function (row) {
            return `
                <tr>
                    ${row
                        .map(function (cell) {
                            return "<td>" + cell + "</td>";
                        })
                        .join("")}
                </tr>
            `;
        })
        .join("");

    return `
        <div style="overflow-x: auto;">
            <table
                style="
                    width: 100%;
                    border-collapse: collapse;
                "
            >
                <thead>
                    <tr>${tableHeaders}</tr>
                </thead>

                <tbody>
                    ${tableRows}
                </tbody>
            </table>
        </div>
    `;
}

/**
 * Render a table through UI.table when available.
 */
function renderImportTable(headers, rows) {
    if (
        window.UI &&
        typeof window.UI.table === "function"
    ) {
        return window.UI.table(headers, rows);
    }

    return buildImportFallbackTable(headers, rows);
}

/**
 * Render a badge through UI.badge when available.
 */
function renderImportBadge(text, className) {
    if (
        window.UI &&
        typeof window.UI.badge === "function"
    ) {
        return window.UI.badge(text);
    }

    return `
        <span class="badge ${className || ""}">
            ${escapeImportHtml(text)}
        </span>
    `;
}

/**
 * Action buttons shown next to each row in the "Recent Ingestion Jobs"
 * table. Every job gets an Insights button so its row/error/duplicate
 * breakdown is visible without re-running the wizard. A job that is
 * already Validated with no row errors also gets a Commit button,
 * so a staged job can be committed straight from this list instead
 * of only from the in-memory wizard flow (which loses its state on
 * refresh or navigation).
 */
/**
 * Single row action: opens the Job Insights modal, whose own footer
 * already carries Commit / Re-validate / Resolve Duplicates, shown only
 * when the job's current state actually allows that action.
 */
function renderImportJobActions(job) {
    return `
        <button
            type="button"
            class="btn"
            style="padding: 4px 10px; font-size: 12px;"
            onclick="ImportWizardActions.showInsights(${job.dbId})"
        >
            <i class="bi bi-bar-chart-line" aria-hidden="true"></i>
            Actions
        </button>
    `;
}

/**
 * Shared top tabs.
 */
function getImportTabs(pendingDuplicateCount) {
    return `
        <div class="tabs">
            <a
                class="tab active"
                href="#"
                onclick="App.navigate('imports'); return false;"
            >
                Import &amp; Mapping Wizard
            </a>

            <a
                class="tab"
                href="#"
                onclick="App.navigate('duplicates'); return false;"
            >
                Duplicate Review Queue
                (${pendingDuplicateCount || 0})
            </a>

            <a
                class="tab"
                href="#"
                onclick="App.navigate('onboarding'); return false;"
            >
                Vendor Onboarding Readiness
            </a>
        </div>
    `;
}

/**
 * Stage 1:
 * Select Source File
 */
window.Pages["imports"] = function () {
    var store = window.Store || {};

    var vendors = Array.isArray(store.vendors)
        ? store.vendors
        : [];

    var jobsPager = window.ImportJobsPager;

    if (!jobsPager.loaded && !jobsPager.loading) {
        loadImportJobsPage(jobsPager.page);
    }

    var importJobs = jobsPager.rows;

    var duplicateCandidates = Array.isArray(
        store.duplicateCandidates
    )
        ? store.duplicateCandidates
        : [];

    var pendingDuplicateCount =
        duplicateCandidates.filter(
            function (duplicate) {
                return duplicate.status ===
                    "Pending Review";
            }
        ).length;

    var vendorOptions;

    if (vendors.length > 0) {
        vendorOptions = vendors
            .map(function (vendor) {
                var vendorId =
                    escapeImportHtml(vendor.id);

                var vendorName =
                    escapeImportHtml(vendor.name);

                var selected =
                    String(
                        window.ImportWizardState.vendorId
                    ) === String(vendor.id)
                        ? "selected"
                        : "";

                return `
                    <option
                        value="${vendorId}"
                        ${selected}
                    >
                        ${vendorName} (${vendorId})
                    </option>
                `;
            })
            .join("");
    } else {
        vendorOptions = `
            <option value="">
                No vendors available
            </option>
        `;
    }

    var recentJobRows = importJobs.map(
        function (job) {
            return [
                "<strong>" +
                    escapeImportHtml(job.id) +
                "</strong>",

                escapeImportHtml(job.vendor),

                escapeImportHtml(job.uploaded),

                escapeImportHtml(job.rows) +
                    " rows (" +
                    escapeImportHtml(job.errors) +
                    " err)",

                renderImportBadge(
                    job.status,
                    "blue"
                ),

                renderImportJobActions(job)
            ];
        }
    );

    return `
        ${getImportTabs(pendingDuplicateCount)}

        <!-- STAGE 1 ACTIVE -->
        <div class="stepper">
            <div class="step active">
                1 · Select Source File
            </div>

            <div class="step">
                2 · Map Columns
            </div>

            <div class="step">
                3 · Preview &amp; Validate
            </div>

            <div class="step">
                4 · Duplicate Check
            </div>

            <div class="step">
                5 · Commit to Staging
            </div>
        </div>

        <article class="callout info" style="margin: 16px 0;">
            <strong>What this wizard does</strong>
            <p style="margin: 6px 0 10px;">
                It prepares a vendor spreadsheet for review. Your upload is not added to live records automatically.
            </p>
            <ol style="margin: 0; padding-left: 20px;">
                <li>Choose the vendor, the kind of data, and its CSV or Excel file.</li>
                <li>Match spreadsheet columns to the platform fields.</li>
                <li>Check invalid or missing values, then review possible duplicates.</li>
                <li>Commit the reviewed records to staging for the controlled import process.</li>
            </ol>
        </article>

        ${getImportMessageContainer()}

        <div class="grid two-col">
            <article class="card">
                <div class="card-title">
                    <div>
                        <h3>Vendor Data Ingestion</h3>

                        <p>
                            Upload CSV or Excel files from legacy
                            vendor systems.
                        </p>
                    </div>
                </div>

                <div class="form-grid">
                    <div class="field full">
                        <label for="importVendorSelect">
                            Acquired Vendor Entity
                            <span style="color: #ef4444;">
                                *
                            </span>
                        </label>

                        <select
                            id="importVendorSelect"
                            onchange="
                                ImportWizardActions.clearFieldError(this)
                            "
                        >
                            ${vendorOptions}
                        </select>
                    </div>

                    <div class="field full">
                        <label for="importEntitySelect">
                            Target Data Entity
                            <span style="color: #ef4444;">
                                *
                            </span>
                        </label>

                        <select
                            id="importEntitySelect"
                            onchange="
                                ImportWizardActions.clearFieldError(this)
                            "
                        >
                            <option
                                value="Customers"
                                ${
                                    window.ImportWizardState.entity ===
                                    "Customers"
                                        ? "selected"
                                        : ""
                                }
                            >
                                Customers &amp; Account Linkages
                            </option>

                            <option
                                value="Locations"
                                ${
                                    window.ImportWizardState.entity ===
                                    "Locations"
                                        ? "selected"
                                        : ""
                                }
                            >
                                Customer Facilities &amp; Sites
                            </option>

                            <option
                                value="Assets"
                                ${
                                    window.ImportWizardState.entity ===
                                    "Assets"
                                        ? "selected"
                                        : ""
                                }
                            >
                                HVAC Equipment Catalogue
                            </option>

                        </select>
                    </div>

                    <div class="field full">
                        <label for="importFileInput">
                            Select CSV / Excel File
                            <span style="color: #ef4444;">
                                *
                            </span>
                        </label>

                        <input
                            type="file"
                            id="importFileInput"
                            accept=".csv,.xlsx"
                            style="padding: 10px;"
                            onchange="
                                ImportWizardActions.handleFileChange(this)
                            "
                        >

                        <small
                            style="
                                color: #64748b;
                                display: block;
                                margin-top: 4px;
                                font-size: 11px;
                            "
                        >
                            Max 10 MB per upload.
                            Supported formats: CSV and XLSX.
                        </small>

                        <small
                            id="importFileStatus"
                            style="
                                display: none;
                                margin-top: 6px;
                                font-size: 11px;
                            "
                        ></small>
                    </div>

                    <div class="field full">
                        <label for="importBatchDesc">
                            Batch Description (Optional)
                        </label>

                        <input
                            id="importBatchDesc"
                            type="text"
                            value="${escapeImportHtml(
                                window.ImportWizardState
                                    .batchDescription
                            )}"
                            placeholder="e.g. Q4 2026 Customer Master extract from legacy QuickBooks"
                        >
                    </div>
                </div>

                <div
                    style="
                        margin-top: 16px;
                        display: flex;
                        justify-content: flex-end;
                    "
                >
                    <button
                        type="button"
                        class="btn primary"
                        onclick="
                            ImportWizardActions.uploadAndParse()
                        "
                    >
                        Upload &amp; Parse File
                    </button>
                </div>
            </article>

            <article class="card">
                <div class="card-title">
                    <div>
                        <h3>Recent Ingestion Jobs</h3>

                        <p>
                            Historical batch imports, validation
                            outcomes and staging logs.
                        </p>
                    </div>
                </div>

                ${
                    jobsPager.loading && !jobsPager.loaded
                        ? `
                            <div class="callout info">
                                Loading ingestion jobs&hellip;
                            </div>
                        `
                        : recentJobRows.length === 0
                            ? `
                                <div class="callout info">
                                    No ingestion jobs yet.
                                </div>
                            `
                            : renderImportTable(
                                [
                                    "Job ID",
                                    "Vendor",
                                    "Uploaded",
                                    "Total Rows",
                                    "Status",
                                    "Actions"
                                ],
                                recentJobRows
                            )
                }

                ${renderImportJobsPagination(jobsPager)}
            </article>
        </div>
    `;
};

/**
 * Prev / page-count / Next controls for the server-paginated jobs table.
 */
function renderImportJobsPagination(pager) {
    if (!pager.loaded || pager.totalItems === 0) {
        return "";
    }

    var startItem = (pager.page - 1) * pager.pageSize + 1;
    var endItem = Math.min(pager.page * pager.pageSize, pager.totalItems);

    return `
        <nav
            class="pagination"
            aria-label="Ingestion jobs pagination"
            style="margin-top: 12px;"
        >
            <button
                class="btn small"
                type="button"
                ${pager.page <= 1 ? "disabled" : ""}
                onclick="ImportWizardActions.goToJobsPage(${pager.page - 1})"
            >
                Previous
            </button>

            <span aria-live="polite">
                Page ${pager.page} of ${pager.totalPages}
                (${startItem}-${endItem} of ${pager.totalItems})
            </span>

            <button
                class="btn small"
                type="button"
                ${pager.page >= pager.totalPages ? "disabled" : ""}
                onclick="ImportWizardActions.goToJobsPage(${pager.page + 1})"
            >
                Next
            </button>
        </nav>
    `;
}

/**
 * Stage 2:
 * Map Columns
 */
window.Pages["columnMapping"] = function () {
    var store = window.Store || {};

    var duplicateCandidates = Array.isArray(
        store.duplicateCandidates
    )
        ? store.duplicateCandidates
        : [];

    var pendingDuplicateCount =
        duplicateCandidates.filter(
            function (duplicate) {
                return duplicate.status ===
                    "Pending Review";
            }
        ).length;

    // These values must match the backend's own canonical field names
    // (HvacConnect.Api.Services.Imports.ImportFieldMapping's Aliases keys
    // and ValidateXRowAsync's required-field names) exactly. They used to
    // be a separate made-up camelCase vocabulary that the backend had to
    // reverse-engineer through fuzzy alias matching — which silently
    // mapped Sites' "Address" into billing_address instead of address,
    // failing every row. Sending the real names outright removes that
    // whole translation step for anything chosen through this dropdown.
    var canonicalFields = {
        Customers: [["customer_name", "Customer Name"], ["customer_type", "Customer Type"], ["email", "Contact Email"], ["phone", "Contact Phone"], ["contact_name", "Contact Name"], ["billing_address", "Billing Address"], ["account_number", "Account Number"]],
        Locations: [["customer_name", "Customer Name"], ["site_name", "Site Name"], ["address", "Address"], ["city", "City"], ["state", "State"], ["postal_code", "Postal Code"], ["contact_name", "Site Contact Name"], ["contact_phone", "Site Contact Phone"]],
        Assets: [["customer_name", "Customer Name"], ["site_name", "Site Name"], ["manufacturer", "Manufacturer"], ["asset_tag", "Asset Tag"], ["category", "Category"], ["model_number", "Model"], ["serial_number", "Serial Number"], ["refrigerant_type", "Refrigerant Type"], ["install_date", "Install Date"], ["warranty_end_date", "Warranty End Date"], ["legacy_asset_id", "Legacy Asset ID"]]
    }[window.ImportWizardState.entity] || [];
    var mappingRows = (window.ImportWizardState.headers || []).map(function (header) {
        var normalized = header.toLowerCase().replace(/[^a-z]/g, "");
        var inferred = canonicalFields.find(function (field) {
            var key = field[0].toLowerCase().replace(/[^a-z]/g, "");
            return normalized.includes(key) ||
                normalized.includes(field[1].toLowerCase().replace(/[^a-z]/g, ""));
        });
        var selected = window.ImportWizardState.mapping?.[header] || inferred?.[0] || "";
        var options = '<option value="">Do not map</option>' + canonicalFields.map(function (field) {
            return '<option value="' + escapeImportHtml(field[0]) + '" ' + (selected === field[0] ? "selected" : "") + '>' + escapeImportHtml(field[1]) + '</option>';
        }).join("");
        return [escapeImportHtml(header), escapeImportHtml(window.ImportWizardState.sample?.[header] || ""), '<select data-import-source="' + escapeImportHtml(header) + '">' + options + '</select>', "Map if present", "Preserve source value"];
    });

    return `
        ${getImportTabs(pendingDuplicateCount)}

        <!-- STAGE 2 ACTIVE -->
        <div class="stepper">
            <div class="step done">
                1 · Select Source File
            </div>

            <div class="step active">
                2 · Map Columns
            </div>

            <div class="step">
                3 · Preview &amp; Validate
            </div>

            <div class="step">
                4 · Duplicate Check
            </div>

            <div class="step">
                5 · Commit to Staging
            </div>
        </div>

        ${getImportMessageContainer()}

        <article
            class="card"
            style="margin-top: 20px;"
        >
            <div class="card-title">
                <div>
                    <h3>Column Mapping Preview</h3>

                    <p>
                        Map legacy vendor spreadsheet headers
                        to HVAC Connect canonical fields.
                    </p>

                    ${
                        window.ImportWizardState.fileName
                            ? `
                                <small
                                    style="color: #64748b;"
                                >
                                    Source file:
                                    <strong>
                                        ${escapeImportHtml(
                                            window.ImportWizardState
                                                .fileName
                                        )}
                                    </strong>
                                </small>
                            `
                            : ""
                    }
                </div>

                ${renderImportBadge(
                    "Mapping Verified",
                    "blue"
                )}
            </div>

            ${
                renderImportTable(
                    [
                        "Source File Column",
                        "Sample Row Value",
                        "Platform Canonical Field",
                        "Requirement",
                        "Transform Rule"
                    ],
                    mappingRows
                )
            }

            <div
                style="
                    display: flex;
                    justify-content: space-between;
                    align-items: center;
                    margin-top: 16px;
                    gap: 16px;
                    flex-wrap: wrap;
                "
            >
                <small style="color: #64748b;">
                    ${window.ImportWizardState.headers.length} source columns detected · assign canonical fields before validation.
                </small>

                <div
                    style="
                        display: flex;
                        gap: 8px;
                        flex-wrap: wrap;
                    "
                >
                    <button
                        type="button"
                        class="btn"
                        onclick="App.navigate('imports')"
                    >
                        Back
                    </button>

                    <button
                        type="button"
                        class="btn"
                        onclick="
                            ImportWizardActions.saveMapping()
                        "
                    >
                        Save Mapping Template
                    </button>

                    <button
                        type="button"
                        class="btn primary"
                        onclick="
                            ImportWizardActions.runValidation()
                        "
                    >
                        Run Field Validation
                    </button>
                </div>
            </div>
        </article>
    `;
};

/**
 * Stage 3:
 * Preview and Validate
 */
window.Pages["previewValidation"] = function () {
    var store = window.Store || {};

    var duplicateCandidates = Array.isArray(
        store.duplicateCandidates
    )
        ? store.duplicateCandidates
        : [];

    var pendingDuplicateCount =
        duplicateCandidates.filter(
            function (duplicate) {
                return duplicate.status ===
                    "Pending Review";
            }
        ).length;

    var summary = window.ImportWizardState.validationSummary || {};
    var summaryRows = [
        ["Total Records", String(summary.totalRows || 0)],
        ["Valid Records", String(summary.validRows || 0)],
        ["Warnings", String(summary.warningRows || 0)],
        ["Errors", String(summary.errorRows || 0)]
    ];

    var issueRows = (summary.issues || []).map(function (issue) {
        return [escapeImportHtml(issue.rowNumber), escapeImportHtml(issue.field), escapeImportHtml(issue.message)];
    });

    return `
        ${getImportTabs(pendingDuplicateCount)}

        <!-- STAGE 3 ACTIVE -->
        <div class="stepper">
            <div class="step done">
                1 · Select Source File
            </div>

            <div class="step done">
                2 · Map Columns
            </div>

            <div class="step active">
                3 · Preview &amp; Validate
            </div>

            <div class="step">
                4 · Duplicate Check
            </div>

            <div class="step">
                5 · Commit to Staging
            </div>
        </div>

        ${getImportMessageContainer()}

        <article
            class="card"
            style="margin-top: 20px;"
        >
            <div class="card-title">
                <div>
                    <h3>Validation Summary</h3>

                    <p>
                        Review imported records before proceeding.
                    </p>

                    ${
                        window.ImportWizardState.fileName
                            ? `
                                <small
                                    style="color: #64748b;"
                                >
                                    Validated file:
                                    <strong>
                                        ${escapeImportHtml(
                                            window.ImportWizardState
                                                .fileName
                                        )}
                                    </strong>
                                </small>
                            `
                            : ""
                    }
                </div>

                ${renderImportBadge(
                    "Ready for Review",
                    "blue"
                )}
            </div>

            ${
                renderImportTable(
                    ["Metric", "Count"],
                    summaryRows
                )
            }

            <div style="margin-top: 20px;">
                <h4>Validation Issues</h4>

                ${
                    renderImportTable(
                        ["Row", "Field", "Issue"],
                        issueRows
                    )
                }
            </div>

            <div
                style="
                    display: flex;
                    justify-content: flex-end;
                    gap: 8px;
                    margin-top: 20px;
                    flex-wrap: wrap;
                "
            >
                <button
                    type="button"
                    class="btn"
                    onclick="
                        App.navigate('columnMapping')
                    "
                >
                    Back to Mapping
                </button>

                <button
                    type="button"
                    class="btn primary"
                    onclick="ImportWizardActions.commitImport()"
                    ${!summary.totalRows || summary.errorRows ? "disabled" : ""}
                >
                    Commit Valid Records
                </button>

                <button
                    type="button"
                    class="btn primary"
                    onclick="
                        App.navigate('duplicates')
                    "
                >
                    Proceed to Duplicate Check
                </button>
            </div>
        </article>
    `;
};

/**
 * Import Wizard actions.
 */
window.ImportWizardActions = {
    /**
     * Navigate the "Recent Ingestion Jobs" table to a different page by
     * re-fetching it from the server.
     */
    goToJobsPage: function (page) {
        var pager = window.ImportJobsPager;

        if (page < 1 || page > pager.totalPages || page === pager.page) {
            return;
        }

        pager.loaded = false;
        loadImportJobsPage(page);
    },

    /**
     * Remove error styling after the user changes a field.
     */
    clearFieldError: function (field) {
        if (!field) {
            return;
        }

        field.removeAttribute("aria-invalid");
        field.style.borderColor = "";
        field.style.boxShadow = "";
    },

    /**
     * Show file selection status immediately.
     */
    handleFileChange: function (fileInput) {
        this.clearFieldError(fileInput);
        hideImportMessage();

        var fileStatus = document.getElementById(
            "importFileStatus"
        );

        if (
            !fileInput ||
            !fileInput.files ||
            fileInput.files.length === 0
        ) {
            if (fileStatus) {
                fileStatus.style.display = "none";
                fileStatus.textContent = "";
            }

            return;
        }

        var selectedFile = fileInput.files[0];
        var maximumFileSize = 10 * 1024 * 1024;
        var allowedExtensions = [
            "csv",
            "xlsx"
        ];

        var fileNameParts =
            selectedFile.name.split(".");

        var fileExtension =
            fileNameParts.length > 1
                ? fileNameParts.pop().toLowerCase()
                : "";

        if (!allowedExtensions.includes(fileExtension)) {
            showImportMessage(
                '"' +
                selectedFile.name +
                '" is not supported. Select a CSV or XLSX file.',
                "error"
            );

            markImportFieldInvalid(fileInput);

            if (fileStatus) {
                fileStatus.style.display = "block";
                fileStatus.style.color = "#991b1b";
                fileStatus.textContent =
                    "Unsupported file format.";
            }

            return;
        }

        if (selectedFile.size > maximumFileSize) {
            var fileSizeInMb =
                selectedFile.size /
                (1024 * 1024);

            showImportMessage(
                '"' +
                selectedFile.name +
                '" is ' +
                fileSizeInMb.toFixed(2) +
                " MB. The maximum permitted size is 10 MB.",
                "error"
            );

            markImportFieldInvalid(fileInput);

            if (fileStatus) {
                fileStatus.style.display = "block";
                fileStatus.style.color = "#991b1b";
                fileStatus.textContent =
                    "File exceeds the 10 MB limit.";
            }

            return;
        }

        if (fileStatus) {
            var validFileSize =
                selectedFile.size /
                (1024 * 1024);

            fileStatus.style.display = "block";
            fileStatus.style.color = "#166534";
            fileStatus.textContent =
                selectedFile.name +
                " (" +
                validFileSize.toFixed(2) +
                " MB) is ready to upload.";
        }
    },

    /**
     * Validate stage 1 and open column mapping.
     */
    uploadAndParse: async function () {
        hideImportMessage();
        clearImportFieldErrors();

        var vendorSelect =
            document.getElementById(
                "importVendorSelect"
            );

        var entitySelect =
            document.getElementById(
                "importEntitySelect"
            );

        var fileInput =
            document.getElementById(
                "importFileInput"
            );

        var batchDescriptionInput =
            document.getElementById(
                "importBatchDesc"
            );

        if (
            !vendorSelect ||
            !vendorSelect.value
        ) {
            showImportMessage(
                "Select an acquired vendor entity.",
                "error"
            );

            markImportFieldInvalid(
                vendorSelect
            );

            return;
        }

        if (
            !entitySelect ||
            !entitySelect.value
        ) {
            showImportMessage(
                "Select a target data entity.",
                "error"
            );

            markImportFieldInvalid(
                entitySelect
            );

            return;
        }

        if (
            !fileInput ||
            !fileInput.files ||
            fileInput.files.length === 0
        ) {
            showImportMessage(
                "Select a CSV or XLSX file before continuing.",
                "error"
            );

            markImportFieldInvalid(
                fileInput
            );

            return;
        }

        var selectedFile =
            fileInput.files[0];

        var maximumFileSize =
            10 * 1024 * 1024;

        var allowedExtensions = [
            "csv",
            "xlsx"
        ];

        var fileNameParts =
            selectedFile.name.split(".");

        var fileExtension =
            fileNameParts.length > 1
                ? fileNameParts.pop().toLowerCase()
                : "";

        if (
            !allowedExtensions.includes(
                fileExtension
            )
        ) {
            showImportMessage(
                '"' +
                selectedFile.name +
                '" is not supported. Select a CSV or XLSX file.',
                "error"
            );

            markImportFieldInvalid(
                fileInput
            );

            return;
        }

        if (
            selectedFile.size >
            maximumFileSize
        ) {
            var fileSizeInMb =
                selectedFile.size /
                (1024 * 1024);

            showImportMessage(
                '"' +
                selectedFile.name +
                '" is ' +
                fileSizeInMb.toFixed(2) +
                " MB. The maximum permitted size is 10 MB.",
                "error"
            );

            markImportFieldInvalid(
                fileInput
            );

            return;
        }

        const vendor = Store.vendors.find(v => String(v.id) === String(vendorSelect.value));
        const user = Auth.getCurrentUser();
        if (!vendor || !user?.id) {
            showImportMessage("The selected vendor or signed-in user is unavailable.", "error");
            return;
        }
        const form = new FormData();
        form.append("vendorId", vendor.dbId);
        form.append("entityType", entitySelect.value);
        form.append("batchDescription", batchDescriptionInput ? batchDescriptionInput.value.trim() : "");
        form.append("uploadedByUserId", user.id);
        form.append("file", selectedFile, selectedFile.name);
        let uploaded;
        try {
            uploaded = await HvacApi.uploadImport(form);
            await Store.loadFromApi();
        } catch (error) {
            showImportMessage(error.message || "Could not upload and parse this file.", "error");
            return;
        }

        window.ImportWizardState.vendorId = vendor.id;

        window.ImportWizardState.entity =
            entitySelect.value;

        window.ImportWizardState.batchDescription =
            batchDescriptionInput
                ? batchDescriptionInput.value.trim()
                : "";

        window.ImportWizardState.fileName =
            selectedFile.name;

        window.ImportWizardState.fileSize =
            selectedFile.size;
        window.ImportWizardState.importJobId = uploaded.id;
        window.ImportWizardState.importJobCode = uploaded.jobCode;
        window.ImportWizardState.headers = uploaded.headers || [];
        window.ImportWizardState.sample = uploaded.sample || {};

        // A new job was just created — make sure the jobs table re-fetches
        // page 1 (where the newest job will sort to) next time it's shown.
        window.ImportJobsPager.loaded = false;
        window.ImportJobsPager.page = 1;

        showImportMessage(
            '"' + selectedFile.name + '" was parsed and staged as ' + uploaded.jobCode + '. Opening column mapping.',
            "success"
        );

        window.setTimeout(
            function () {
                navigateImportPage(
                    "columnMapping"
                );
            },
            600
        );
    },

    /**
     * Save the current mapping.
     */
    saveMapping: async function () {
        hideImportMessage();

        const mapping = {};
        document.querySelectorAll("[data-import-source]").forEach(function (select) {
            if (select.value) mapping[select.dataset.importSource] = select.value;
        });

        try {
            await HvacApi.updateImport(window.ImportWizardState.importJobId, {
                status: "Mapped",
                mappingConfigJson: JSON.stringify({ entity: window.ImportWizardState.entity, fields: mapping })
            });
            window.ImportWizardState.mapping = mapping;
            await Store.loadFromApi();
        } catch (error) {
            showImportMessage(error.message || "Could not save the mapping.", "error");
            return;
        }

        showImportMessage(
            "The column mapping template was saved successfully.",
            "success"
        );
    },

    /**
     * Run field validation and open stage 3.
     */
    runValidation: async function () {
        hideImportMessage();

        try {
            window.ImportWizardState.validationSummary = await HvacApi.updateImport(window.ImportWizardState.importJobId, { status: "Validated" });
            await Store.loadFromApi();
        } catch (error) {
            showImportMessage(error.message || "Could not validate the import.", "error");
            return;
        }

        showImportMessage(
            "Field validation completed. Opening the validation summary.",
            "success"
        );

        window.setTimeout(
            function () {
                navigateImportPage(
                    "previewValidation"
                );
            },
            600
        );
    },

    commitImport: async function () {
        hideImportMessage();
        try {
            const result = await HvacApi.commitImport(window.ImportWizardState.importJobId);
            await Store.loadFromApi();
            showImportMessage(result.recordsCreated + " records committed from " + result.jobCode + ".", "success");
            window.setTimeout(function () { navigateImportPage("imports"); }, 900);
        } catch (error) {
            showImportMessage(error.message || "Could not commit this import.", "error");
        }
    },

    /**
     * Commit a job directly from the "Recent Ingestion Jobs" list,
     * without depending on the in-memory wizard state.
     */
    commitFromList: async function (jobId) {
        try {
            const result = await HvacApi.commitImport(jobId);
            await Store.loadFromApi();
            App.showToast(
                result.recordsCreated + " records committed from " + result.jobCode + ".",
                "success"
            );
            // The jobs table is paginated over its own request, separate from
            // Store.importJobs — force it to re-fetch the current page so the
            // row's new status shows immediately instead of a stale cache.
            window.ImportJobsPager.loaded = false;
            Router.loadCurrentPage();
        } catch (error) {
            App.showToast(error.message || "Could not commit this import.", "error");
        }
    },

    /**
     * Show a breakdown of one import job: row counts, validation
     * outcome, and what (if anything) is blocking it from being
     * committed.
     */
    showInsights: function (jobId) {
        const job = (Store.importJobs || []).find(function (j) {
            return j.dbId === jobId;
        });

        const modal = document.getElementById("modalContainer");

        if (!job || !modal) {
            return;
        }

        const stat = function (label, value, color) {
            return `
                <div style="text-align: center; padding: 10px 6px;">
                    <div style="font-size: 20px; font-weight: 700; color: ${color || "#0f172a"};">
                        ${escapeImportHtml(value)}
                    </div>
                    <div style="font-size: 11px; color: #64748b; margin-top: 2px;">
                        ${escapeImportHtml(label)}
                    </div>
                </div>
            `;
        };

        const canCommit =
            job.status === "Validated" &&
            Number(job.errorRows) === 0;

        let guidanceHtml = "";

        if (job.status === "Committed") {
            guidanceHtml = `
                <div class="callout success" style="margin-top: 14px;">
                    This job has already been committed to the registry.
                </div>
            `;
        } else if (canCommit) {
            guidanceHtml = `
                <div class="callout success" style="margin-top: 14px;">
                    Validated with no row errors. Ready to commit.
                </div>
            `;
        } else if (job.status === "Duplicate Review") {
            guidanceHtml = `
                <div class="callout warning" style="margin-top: 14px;">
                    ${job.duplicateRows || 0} duplicate candidate(s) are still pending review.
                    Resolve them in the Duplicate Review Queue before this job can be committed.
                </div>
            `;
        } else if (Number(job.errorRows) > 0) {
            guidanceHtml = `
                <div class="callout warning" style="margin-top: 14px;">
                    ${job.errorRows} row(s) failed validation. If the source data or mapping
                    needs fixing, re-open the Import &amp; Mapping Wizard for this vendor and
                    entity and re-upload. If a validation rule itself was recently corrected,
                    use "Re-validate" below to re-check these same rows in place, without
                    re-uploading.
                </div>
            `;
        } else {
            guidanceHtml = `
                <div class="callout info" style="margin-top: 14px;">
                    This job is still staged (${escapeImportHtml(job.status)}). Save a column
                    mapping and run validation in the Import &amp; Mapping Wizard before it can
                    be committed.
                </div>
            `;
        }

        modal.innerHTML = `
            <div class="modal-overlay">
                <div class="modal">
                    <div class="modal-header">
                        <h2>${escapeImportHtml(job.id)} — Job Insights</h2>
                        <button class="close-btn" onclick="App.closeModal()">
                            <i class="bi bi-x-lg" aria-hidden="true"></i>
                        </button>
                    </div>

                    <div class="modal-body">
                        <div class="form-grid">
                            <div class="field">
                                <label>Vendor</label>
                                <div>${escapeImportHtml(job.vendor)}</div>
                            </div>

                            <div class="field">
                                <label>Entity</label>
                                <div>${escapeImportHtml(job.entity)}</div>
                            </div>

                            <div class="field">
                                <label>Source File</label>
                                <div>${escapeImportHtml(job.fileName || "Not recorded")}</div>
                            </div>

                            <div class="field">
                                <label>Uploaded</label>
                                <div>${escapeImportHtml(job.uploaded)}</div>
                            </div>
                        </div>

                        <div
                            style="
                                display: grid;
                                grid-template-columns: repeat(5, 1fr);
                                gap: 4px;
                                margin-top: 16px;
                                padding: 8px;
                                border: 1px solid #e2e8f0;
                                border-radius: 8px;
                                background: #f8fafc;
                            "
                        >
                            ${stat("Total", job.totalRows ?? job.rows, "#0f172a")}
                            ${stat("Valid", job.validRows ?? "—", "#15803d")}
                            ${stat("Warnings", job.warningRows ?? "—", "#b45309")}
                            ${stat("Errors", job.errorRows ?? job.errors, Number(job.errorRows) > 0 ? "#b91c1c" : "#15803d")}
                            ${stat("Duplicates", job.duplicateRows ?? "—", Number(job.duplicateRows) > 0 ? "#b91c1c" : "#15803d")}
                        </div>

                        ${guidanceHtml}
                    </div>

                    <div class="modal-footer">
                        <button class="btn" onclick="App.closeModal()">Close</button>
                        ${
                            canCommit
                                ? `
                                    <button
                                        class="btn primary"
                                        onclick="App.closeModal(); ImportWizardActions.commitFromList(${job.dbId})"
                                    >
                                        Commit Now
                                    </button>
                                `
                                : ""
                        }
                        ${
                            job.status === "Duplicate Review"
                                ? `
                                    <button
                                        class="btn primary"
                                        onclick="App.closeModal(); App.navigate('duplicates')"
                                    >
                                        Resolve Duplicates
                                    </button>
                                `
                                : ""
                        }
                        ${
                            job.status === "Mapped" && Number(job.errorRows) > 0
                                ? `
                                    <button
                                        class="btn primary"
                                        onclick="App.closeModal(); ImportWizardActions.revalidate(${job.dbId})"
                                    >
                                        Re-validate
                                    </button>
                                `
                                : ""
                        }
                    </div>
                </div>
            </div>
        `;

        modal.style.display = "flex";
    },

    /**
     * Re-run validation on an already-staged job in place. This calls the
     * same PATCH {status: "Validated"} endpoint the wizard's "Run Field
     * Validation" button uses, but keyed by job id instead of the
     * in-memory wizard state — so it still works after a page reload, or
     * when a validation rule was fixed after the job was first staged.
     */
    revalidate: async function (jobId) {
        try {
            const result = await HvacApi.updateImport(jobId, { status: "Validated" });
            await Store.loadFromApi();

            const errorCount = result.errorRows || 0;

            App.showToast(
                errorCount > 0
                    ? errorCount + " row(s) still fail validation."
                    : "Validation passed. This job is ready to commit.",
                errorCount > 0 ? "error" : "success"
            );

            window.ImportJobsPager.loaded = false;
            Router.loadCurrentPage();
        } catch (error) {
            App.showToast(error.message || "Could not re-validate this import.", "error");
        }
    }
};
