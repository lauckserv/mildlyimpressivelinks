// Small helpers called from Blazor via JS interop.
window.mildlyimpressive = {
    tzOffset: () => new Date().getTimezoneOffset(),
    copy: (text) => navigator.clipboard.writeText(text),
};
