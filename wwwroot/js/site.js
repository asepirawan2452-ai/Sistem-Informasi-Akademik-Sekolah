// Password visibility toggle
document.addEventListener("click", (event) => {
    const toggle = event.target.closest("[data-password-toggle]");
    if (!toggle) return;

    const wrapper = toggle.closest(".password-field-wrapper");
    const input = wrapper?.querySelector("input");
    if (!input) return;

    const isVisible = input.type === "text";
    input.type = isVisible ? "password" : "text";
    toggle.setAttribute("aria-pressed", String(!isVisible));
    toggle.setAttribute("aria-label", isVisible ? "Tampilkan kata sandi" : "Sembunyikan kata sandi");
    toggle.querySelector("[data-eye-visible]").hidden = !isVisible;
    toggle.querySelector("[data-eye-hidden]").hidden = isVisible;
});

// SweetAlert confirmation handler for declarative forms
document.addEventListener("submit", function (event) {
    const form = event.target;
    if (!(form instanceof HTMLFormElement)) return;

    const message = form.getAttribute("data-swal-confirm");
    if (!message || form.dataset.swalConfirmed === "true") return;

    event.preventDefault();
    if (!window.Swal) {
        if (window.confirm(message)) {
            form.dataset.swalConfirmed = "true";
            form.submit();
        }
        return;
    }

    const title = form.getAttribute("data-swal-title") || "Konfirmasi Tindakan";
    const icon = form.getAttribute("data-swal-icon") || "warning";
    const confirmText = form.getAttribute("data-swal-confirm-text") || "Ya, Lanjutkan";
    const cancelText = form.getAttribute("data-swal-cancel-text") || "Batal";
    const confirmColor = form.getAttribute("data-swal-confirm-color") || (icon === "warning" ? "#dc3545" : "#005743");

    window.Swal.fire({
        title: title,
        text: message,
        icon: icon,
        showCancelButton: true,
        confirmButtonText: confirmText,
        cancelButtonText: cancelText,
        confirmButtonColor: confirmColor,
        cancelButtonColor: "#64748b",
        reverseButtons: true
    }).then((result) => {
        if (result.isConfirmed) {
            form.dataset.swalConfirmed = "true";
            form.submit();
        }
    });
});

// Trigger SweetAlert notifications for TempData flash messages
document.addEventListener("DOMContentLoaded", function () {
    const flashNodes = document.querySelectorAll("[data-swal-flash]");
    if (!flashNodes.length || !window.Swal) return;

    flashNodes.forEach((node) => {
        const type = node.getAttribute("data-swal-type") || "info";
        const title = node.getAttribute("data-swal-title") || "";
        const message = node.getAttribute("data-swal-message") || "";
        if (!message) return;

        window.Swal.fire({
            icon: type,
            title: title,
            text: message,
            confirmButtonText: "OK",
            confirmButtonColor: type === "error" ? "#dc3545" : type === "warning" ? "#d97706" : "#005743",
            timer: type === "success" ? 3200 : null
        });
    });
});
