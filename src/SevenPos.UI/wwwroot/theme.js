// Light or dark mode, saved per device. The <head> of App.razor applies the saved theme before the first paint;
// this module is what the top bar's button (Layout/ThemeToggle) calls. Loaded with Blazor JS isolation.
const key = "7pos-theme";

export function getTheme() {
    return document.documentElement.dataset.theme === "dark" ? "dark" : "light";
}

export function setTheme(theme) {
    document.documentElement.dataset.theme = theme;
    try { localStorage.setItem(key, theme); } catch { /* private mode: the choice lasts until the page closes */ }
}
