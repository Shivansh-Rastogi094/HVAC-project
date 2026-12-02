/**
 * HVAC Connect - Authentication & Session Manager
 * Handles login, session state, role switching and navigation guards.
 */

const AUTH_STORAGE_KEY = "hvac_connect_current_user";
const TOKEN_STORAGE_KEY = "hvac_connect_tokens";
const ROLE_KEYS = { SuperAdmin: "superadmin", VendorAdmin: "vendoradmin", ServiceCoordinator: "coordinator", Technician: "technician", EndUser: "enduser" };
const ROLE_LABELS = { SuperAdmin: "Super Admin", VendorAdmin: "Vendor Admin", ServiceCoordinator: "Service Coordinator", Technician: "Technician", EndUser: "End User" };

function toSessionUser(user) {
    return { ...user, vendorDbId: user.vendorId, vendorId: user.vendorCode || user.vendorId,
        employeeId: user.employeeCode || user.employeeId, specialization: user.specialisation || user.specialization,
        roleKey: ROLE_KEYS[user.role] || "enduser", role: ROLE_LABELS[user.role] || user.role,
        avatar: (user.name || "U").split(" ").map(x => x[0]).join("").slice(0, 2).toUpperCase(),
        workspace: user.vendorName || user.customerName || "Registered Client Facility" };
}

const Auth = {
    /**
     * Get currently logged-in user from localStorage, or null
     */
    getCurrentUser() {
        try {
            const raw = sessionStorage.getItem(AUTH_STORAGE_KEY) ||
                localStorage.getItem(AUTH_STORAGE_KEY);
            return raw ? JSON.parse(raw) : null;
        } catch (e) {
            console.error("Failed to parse user session", e);
            return null;
        }
    },

    /**
     * Get the stored JWT pair ({ accessToken, refreshToken, ...expiry }), or null
     */
    getTokens() {
        try {
            const raw = sessionStorage.getItem(TOKEN_STORAGE_KEY) ||
                localStorage.getItem(TOKEN_STORAGE_KEY);
            return raw ? JSON.parse(raw) : null;
        } catch (e) {
            return null;
        }
    },

    isRemembered() {
        return localStorage.getItem(AUTH_STORAGE_KEY) !== null;
    },

    /**
     * Store the user and tokens returned by login, signup or refresh
     */
    applyAuthResult(result, remember = this.isRemembered()) {
        const user = toSessionUser(result.user);
        this.setSession(user, remember, { accessToken: result.accessToken, accessTokenExpiresAt: result.accessTokenExpiresAt,
            refreshToken: result.refreshToken, refreshTokenExpiresAt: result.refreshTokenExpiresAt });
        return user;
    },

    async refreshSession() {
        const current = this.getCurrentUser();
        if (!window.HvacApi) return current;
        if (!current || !current.id || !this.getTokens()) {
            this.clearSession();
            return null;
        }
        try {
            const profile = await window.HvacApi.me();
            const updated = toSessionUser(profile);
            this.setSession(updated, this.isRemembered());
            return updated;
        } catch (error) {
            this.clearSession();
            return null;
        }
    },

    /**
     * Authenticate with email and password
     */
    async login(email, password, remember = false) {
        if (window.HvacApi) {
            try {
                const result = await window.HvacApi.login(email, password);
                const user = this.applyAuthResult(result, remember);
                return { success: true, user };
            } catch (error) {
                return { success: false, error: error.message || "Unable to connect to the API." };
            }
        }
        return { success: false, error: "The HVAC Connect API client is not loaded." };
    },

    /**
     * Register a new user
     */
    async signup(name, email, password, companyName = "", billingAddress = "") {
        if (window.HvacApi) {
            try {
                const parts = name.trim().split(/\s+/);
                // Create the account only; the user must sign in afterwards, so the returned tokens are not stored.
                await window.HvacApi.signup({ firstName: parts[0] || "", lastName: parts.slice(1).join(" "),
                    email, password, companyName, billingAddress });
                return { success: true };
            } catch (error) {
                return { success: false, error: error.message || "Unable to create account." };
            }
        }
        return { success: false, error: "The HVAC Connect API client is not loaded." };
    },

    /**
     * Persist user session
     */
    setSession(user, remember = false, tokens = this.getTokens()) {
        this.clearSession();
        const storage = remember ? localStorage : sessionStorage;
        storage.setItem(AUTH_STORAGE_KEY, JSON.stringify(user));
        if (tokens) storage.setItem(TOKEN_STORAGE_KEY, JSON.stringify(tokens));
    },

    /**
     * Clear user session and redirect to login
     */
    logout() {
        // Revoke the refresh token server-side; best effort, the local session is cleared regardless.
        const refreshToken = this.getTokens()?.refreshToken;
        if (refreshToken && window.HvacApi) window.HvacApi.logout(refreshToken).catch(() => {});
        this.clearSession();
        window.location.replace("index.html");
    },

    clearSession() {
        for (const storage of [localStorage, sessionStorage]) {
            storage.removeItem(AUTH_STORAGE_KEY);
            storage.removeItem(TOKEN_STORAGE_KEY);
        }
    },

    /**
     * Called by the API client when the access token is rejected and cannot be refreshed
     */
    handleSessionExpired() {
        this.clearSession();
        window.location.replace("index.html");
    },

    /**
     * Navigation guard for protected pages
     */
    requireAuth() {
        const user = this.getCurrentUser();
        if (!user || !this.getTokens()) {
            window.location.replace("index.html");
            return null;
        }
        return user;
    },

    /**
     * Get default landing page for user's role
     */
    getDefaultLandingPage(user) {
        if (!user) return "dashboard";
        switch (user.roleKey) {
            case "vendoradmin": return "vendor-dashboard";
            case "coordinator": return "coordinator-dashboard";
            case "technician": return "technician-dashboard";
            case "enduser": return "enduser-dashboard";
            case "superadmin":
            default:
                return "dashboard";
        }
    }
};

// Export to window for vanilla JS access across script tags
window.Auth = Auth;
