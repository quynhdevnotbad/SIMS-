// SIMS.Web/wwwroot/js/sims-ui.js
// Accessible <dialog> confirmation modal, focus trap, Esc/backdrop dismiss, double-submit guard, and dirty-form logout warning.
(function () {
    'use strict';

    const dialog = document.getElementById('simsConfirmModal');
    const titleEl = document.getElementById('simsConfirmTitle');
    const bodyEl = document.getElementById('simsConfirmBody');
    const cancelBtn = document.getElementById('simsConfirmCancelBtn');
    const confirmBtn = document.getElementById('simsConfirmSubmitBtn');
    const iconWrap = document.getElementById('simsConfirmIconWrap');

    let activeForm = null;
    let triggerEl = null;
    let isSubmittingModal = false;
    let formIsDirty = false;

    function getFocusableElements(container) {
        return Array.from(container.querySelectorAll(
            'button:not([disabled]), [href], input:not([disabled]), select:not([disabled]), textarea:not([disabled]), [tabindex]:not([tabindex="-1"])'
        ));
    }

    function openConfirmModal(options) {
        if (!dialog || !titleEl || !bodyEl || !cancelBtn || !confirmBtn) {
            return false;
        }

        activeForm = options.form;
        triggerEl = options.trigger || document.activeElement;
        isSubmittingModal = false;

        titleEl.textContent = options.title || dialog.getAttribute('data-default-confirm') || 'Confirm';
        bodyEl.textContent = options.body || '';
        confirmBtn.textContent = options.actionLabel || dialog.getAttribute('data-default-confirm') || 'Confirm';
        cancelBtn.textContent = options.cancelLabel || dialog.getAttribute('data-default-cancel') || 'Cancel';

        confirmBtn.disabled = false;
        cancelBtn.disabled = false;

        const isPrimary = options.variant === 'primary';
        confirmBtn.classList.remove('btn-danger-ui', 'btn-primary-ui');
        confirmBtn.classList.add(isPrimary ? 'btn-primary-ui' : 'btn-danger-ui');
        if (iconWrap) {
            iconWrap.classList.toggle('is-info', isPrimary);
        }

        if (typeof dialog.showModal === 'function') {
            if (!dialog.open) {
                dialog.showModal();
            }
        } else {
            dialog.setAttribute('open', 'open');
        }

        // Always focus the safe Cancel button first (WCAG alertdialog best practice)
        window.requestAnimationFrame(function () {
            cancelBtn.focus();
        });
        return true;
    }

    function closeConfirmModal() {
        if (!dialog || isSubmittingModal) return;
        if (typeof dialog.close === 'function' && dialog.open) {
            dialog.close();
        } else {
            dialog.removeAttribute('open');
        }
        const restoreTarget = triggerEl;
        activeForm = null;
        triggerEl = null;
        if (restoreTarget && typeof restoreTarget.focus === 'function') {
            restoreTarget.focus();
        }
    }

    if (dialog && cancelBtn && confirmBtn) {
        cancelBtn.addEventListener('click', closeConfirmModal);

        dialog.addEventListener('cancel', function (e) {
            if (isSubmittingModal) {
                e.preventDefault();
                return;
            }
            e.preventDefault();
            closeConfirmModal();
        });

        dialog.addEventListener('click', function (e) {
            if (e.target === dialog) {
                closeConfirmModal();
            }
        });

        // Keyboard focus trap inside modal
        dialog.addEventListener('keydown', function (e) {
            if (e.key !== 'Tab') return;
            const focusables = getFocusableElements(dialog);
            if (focusables.length === 0) return;
            const first = focusables[0];
            const last = focusables[focusables.length - 1];
            if (e.shiftKey) {
                if (document.activeElement === first || !dialog.contains(document.activeElement)) {
                    e.preventDefault();
                    last.focus();
                }
            } else {
                if (document.activeElement === last || !dialog.contains(document.activeElement)) {
                    e.preventDefault();
                    first.focus();
                }
            }
        });

        confirmBtn.addEventListener('click', function () {
            if (!activeForm || isSubmittingModal) return;
            isSubmittingModal = true;
            confirmBtn.disabled = true;
            cancelBtn.disabled = true;
            confirmBtn.textContent = dialog.getAttribute('data-default-processing') || 'Processing...';
            activeForm.setAttribute('data-confirmed', 'true');
            formIsDirty = false;
            activeForm.submit();
        });
    }

    // Track unsaved changes on create/edit forms
    document.querySelectorAll('form[method="post"]').forEach(function (form) {
        if (form.hasAttribute('data-confirm-title') || form.hasAttribute('data-logout-form')) {
            return;
        }
        if (form.querySelector('input:not([type="hidden"]), textarea, select')) {
            form.addEventListener('input', function () { formIsDirty = true; });
            form.addEventListener('change', function () { formIsDirty = true; });
            form.addEventListener('submit', function () { formIsDirty = false; });
        }
    });

    // Global submit interceptor for confirmation modals, dirty-logout guard, and double-submit prevention
    document.addEventListener('submit', function (e) {
        const form = e.target;
        if (!(form instanceof HTMLFormElement)) return;

        // 1. Logout guard when unsaved form edits exist
        if (form.hasAttribute('data-logout-form') && formIsDirty && form.getAttribute('data-confirmed') !== 'true') {
            e.preventDefault();
            openConfirmModal({
                form: form,
                trigger: e.submitter || document.activeElement,
                title: form.getAttribute('data-dirty-title') || 'Sign out with unsaved changes?',
                body: form.getAttribute('data-dirty-body') || 'You have unsaved edits on this page. Signing out now will discard them.',
                actionLabel: form.getAttribute('data-dirty-action') || 'Sign out',
                variant: 'danger'
            });
            return;
        }

        // 2. Explicit confirmation modal forms
        if (form.hasAttribute('data-confirm-title') && form.getAttribute('data-confirmed') !== 'true') {
            e.preventDefault();
            openConfirmModal({
                form: form,
                trigger: e.submitter || document.activeElement,
                title: form.getAttribute('data-confirm-title'),
                body: form.getAttribute('data-confirm-body'),
                actionLabel: form.getAttribute('data-confirm-action'),
                variant: form.getAttribute('data-confirm-variant') || 'danger'
            });
            return;
        }

        // 3. Double-submit protection for all POST forms
        if ((form.method || '').toLowerCase() === 'post') {
            if (form.getAttribute('data-submitting') === 'true') {
                e.preventDefault();
                return;
            }
            form.setAttribute('data-submitting', 'true');
            const submitter = e.submitter || form.querySelector('button[type="submit"]');
            if (submitter && submitter instanceof HTMLButtonElement) {
                submitter.disabled = true;
                const loadingText = submitter.getAttribute('data-loading-text');
                if (loadingText) {
                    submitter.textContent = loadingText;
                }
            }
        }
    });
})();
