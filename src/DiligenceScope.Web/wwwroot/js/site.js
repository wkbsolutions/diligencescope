// Shared page behavior. No inline script anywhere (CLAUDE.md section 5): pages hook in through ids and data-*.
(() => {
    'use strict';

    // Modal forms: htmx swaps a form partial into #modal-container; then show the modal.
    document.body.addEventListener('htmx:afterSwap', event => {
        if (event.detail.target.id === 'modal-container') {
            bootstrap.Modal.getOrCreateInstance(document.getElementById('app-modal')).show();
        }
    });

    // Form checks (decision H15 B). The validation tag helper writes required / minlength / maxlength / type="email"
    // and data-match from the DataAnnotations; this shows the browser's verdict inline, in Bootstrap style, before a
    // round trip. Without JavaScript the browser shows its own messages; the server checks everything either way.
    const feedbackFor = field => field.parentElement.querySelector('.invalid-feedback');

    const checkMatch = field => {
        const other = document.getElementById(field.dataset.match);
        field.setCustomValidity(other && field.value !== other.value ? field.dataset.matchMessage : '');
    };

    const show = field => {
        const invalid = !field.validity.valid;
        field.classList.toggle('is-invalid', invalid);
        if (invalid) {
            field.setAttribute('aria-invalid', 'true');
        } else {
            field.removeAttribute('aria-invalid');
        }
        const feedback = feedbackFor(field);
        if (feedback) {
            feedback.textContent = invalid ? field.validationMessage : '';
        }
    };

    for (const form of document.querySelectorAll('form')) {
        form.noValidate = true; // we show the messages instead of the browser's pop-ups
        for (const field of form.querySelectorAll('input, select, textarea')) {
            const feedback = feedbackFor(field);
            if (feedback && field.id) {
                feedback.id ||= `${field.id}-feedback`;
                field.setAttribute('aria-describedby', `${field.getAttribute('aria-describedby') ?? ''} ${feedback.id}`.trim());
            }
        }

        form.addEventListener('input', event => {
            form.querySelectorAll('[data-match]').forEach(checkMatch);
            const field = event.target;
            if (form.dataset.checked || field.classList.contains('is-invalid')) {
                show(field);
                form.querySelectorAll('[data-match]').forEach(show);
            }
        });

        form.addEventListener('submit', event => {
            form.querySelectorAll('[data-match]').forEach(checkMatch);
            if (form.checkValidity()) {
                return;
            }

            event.preventDefault();
            form.dataset.checked = 'true';
            const fields = [...form.elements].filter(field => field.willValidate);
            fields.forEach(show);
            fields.find(field => !field.validity.valid)?.focus();
        });
    }

    // Toasts: the server sends HX-Trigger: {"showToast": {"message": "...", "kind": "success"}}.
    const toastKinds = { success: 'text-bg-success', danger: 'text-bg-danger', warning: 'text-bg-warning', info: 'text-bg-info' };

    document.body.addEventListener('showToast', event => {
        const detail = event.detail ?? {};
        const container = document.getElementById('toast-container');
        if (!container || typeof detail.message !== 'string') {
            return;
        }

        const toast = document.createElement('div');
        toast.className = `toast align-items-center border-0 ${toastKinds[detail.kind] ?? toastKinds.info}`;
        toast.setAttribute('role', detail.kind === 'danger' ? 'alert' : 'status');

        const row = document.createElement('div');
        row.className = 'd-flex';
        const body = document.createElement('div');
        body.className = 'toast-body';
        body.textContent = detail.message; // text only, never HTML
        const close = document.createElement('button');
        close.type = 'button';
        close.className = 'btn-close me-2 m-auto';
        close.setAttribute('data-bs-dismiss', 'toast');
        close.setAttribute('aria-label', 'Close');

        row.append(body, close);
        toast.append(row);
        container.append(toast);
        toast.addEventListener('hidden.bs.toast', () => toast.remove());
        bootstrap.Toast.getOrCreateInstance(toast).show();
    });
})();
