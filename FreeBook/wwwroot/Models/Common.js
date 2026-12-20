// Shared helpers for the admin views. Loaded from _LayoutAdmin after the
// DataTables plugins and the one-time localized string bundle, so every page
// gets the same defaults without redeclaring anything.
(function () {
    'use strict';

    function strings() {
        return window.bookify || {};
    }

    /**
     * Apply localized DataTables strings to the global defaults. Falls back to
     * English if a key is missing. Called once when this file loads.
     */
    function initDataTablesLanguage() {
        if (!window.jQuery || !jQuery.fn.dataTable) { return; }

        const src = strings().dt || {};
        const paginate = src.paginate || {};
        const aria = src.aria || {};
        const dt = {
            search:       src.search       || 'Search:',
            lengthMenu:   src.lengthMenu   || 'Show _MENU_ entries',
            info:         src.info         || 'Showing _START_ to _END_ of _TOTAL_ entries',
            infoEmpty:    src.infoEmpty    || 'Showing 0 to 0 of 0 entries',
            infoFiltered: src.infoFiltered || '(filtered from _MAX_ total entries)',
            zeroRecords:  src.zeroRecords  || 'No matching records found',
            emptyTable:   src.emptyTable   || 'No data available in table',
            loadingRecords: src.loadingRecords || 'Loading...',
            processing:   src.processing   || 'Processing...',
            paginate: {
                first:    paginate.first    || 'First',
                previous: paginate.previous || 'Previous',
                next:     paginate.next     || 'Next',
                last:     paginate.last     || 'Last'
            },
            aria: {
                sortAscending:  aria.sortAscending  || ': activate to sort column ascending',
                sortDescending: aria.sortDescending || ': activate to sort column descending'
            }
        };

        jQuery.extend(true, jQuery.fn.dataTable.defaults, { language: dt });
    }

    function clearValidation(modal) {
        if (!modal) {
            return;
        }
        modal.querySelectorAll('.field-validation-error').forEach(el => el.textContent = '');
        modal.querySelectorAll('.field-validation-valid').forEach(el => el.textContent = '');
        modal.querySelectorAll('.input-validation-error').forEach(el => el.classList.remove('input-validation-error'));
        modal.querySelectorAll('.validation-summary-errors').forEach(el => el.classList.add('d-none'));
    }

    function confirmDelete() {
        const ui = strings().ui || {};
        const arabic = (document.documentElement.lang || '').toLowerCase().startsWith('ar');
        const fallback = arabic
            ? {
                title: 'هل أنت متأكد؟',
                text: 'لن تتمكن من التراجع!',
                confirm: 'نعم، احذفها',
                cancel: 'الغاء'
            }
            : {
                title: 'Are you sure?',
                text: 'You will not be able to undo this!',
                confirm: 'Yes, delete it',
                cancel: 'Cancel'
            };

        return Swal.fire({
            title: ui.deleteTitle || fallback.title,
            text: ui.deleteText || fallback.text,
            icon: 'warning',
            showCancelButton: true,
            confirmButtonColor: '#3085d6',
            cancelButtonColor: '#d33',
            confirmButtonText: ui.deleteConfirm || fallback.confirm,
            cancelButtonText: ui.deleteCancel || fallback.cancel
        });
    }

    /**
     * Neutral confirmation for actions that are not deletions (renewals,
     * reversible toggles). Same look as confirmDelete but without the
     * "you cannot undo this" promise.
     */
    function confirmAction(message) {
        const ui = strings().ui || {};
        const arabic = (document.documentElement.lang || '').toLowerCase().startsWith('ar');
        const fallback = arabic
            ? { title: 'هل أنت متأكد؟', confirm: 'نعم', cancel: 'الغاء' }
            : { title: 'Are you sure?', confirm: 'Yes', cancel: 'Cancel' };

        return Swal.fire({
            title: ui.confirmTitle || fallback.title,
            text: message,
            icon: 'question',
            showCancelButton: true,
            confirmButtonColor: '#3085d6',
            cancelButtonColor: '#6c757d',
            confirmButtonText: ui.confirm || fallback.confirm,
            cancelButtonText: ui.confirmCancel || fallback.cancel
        });
    }

    /**
     * Forms opt in with data-confirm="localized message". The confirmation text
     * arrives as an HTML-decoded data attribute, so placeholders/quotes in the
     * translation can no longer break inline JavaScript.
     */
    function bindConfirmForms() {
        if (!window.jQuery) { return; }
        jQuery(document).on('submit', 'form[data-confirm]', function (event) {
            const form = this;
            if (form.dataset.confirmed === 'true') { return; }
            event.preventDefault();
            confirmAction(form.dataset.confirm).then(function (result) {
                if (result.isConfirmed) {
                    form.dataset.confirmed = 'true';
                    form.submit();
                }
            });
        });
    }

    /**
     * Canvas charts have no accessible text. Label each chart from its card
     * title so screen readers announce what the graphic represents.
     */
    function labelCharts() {
        document.querySelectorAll('.chart-box canvas').forEach(function (canvas) {
            if (canvas.hasAttribute('role')) { return; }
            const card = canvas.closest('.card');
            const title = card ? card.querySelector('.card-title') : null;
            canvas.setAttribute('role', 'img');
            canvas.setAttribute('aria-label', title ? title.textContent.trim() : 'Chart');
        });
    }

    /**
     * Light/dark theme toggle. Shares the bookify-theme localStorage key and
     * the data-theme attribute on <html> with the public site, so the choice
     * follows the user between the storefront and the admin. theme.css applies
     * the dark palette from html[data-theme="dark"]; default is light.
     */
    function initThemeToggle() {
        const toggle = document.getElementById('themeToggle');
        if (!toggle) { return; }

        const icon = toggle.querySelector('i');
        const STORAGE_KEY = 'bookify-theme';

        function isDark() {
            return document.documentElement.getAttribute('data-theme') === 'dark';
        }

        function render() {
            const dark = isDark();
            if (icon) {
                icon.className = dark ? 'fas fa-sun' : 'fas fa-moon';
            }
            toggle.setAttribute('aria-pressed', dark ? 'true' : 'false');
        }

        toggle.addEventListener('click', function () {
            const next = isDark() ? 'light' : 'dark';
            document.documentElement.setAttribute('data-theme', next);
            try {
                localStorage.setItem(STORAGE_KEY, next);
            } catch (e) {
                /* Storage unavailable (private mode); the theme still applies to this page. */
            }
            render();
        });

        // Sync the icon/aria state with the theme the layout bootstrap applied.
        render();
    }

    window.initDataTablesLanguage = initDataTablesLanguage;
    window.clearValidation = clearValidation;
    window.confirmDelete = confirmDelete;
    window.confirmAction = confirmAction;
    window.initThemeToggle = initThemeToggle;

    // Keep the initializers independent. An error in an optional feature (e.g.
    // DataTables or Swal not present on a page) must not prevent the theme toggle
    // from binding, and vice versa.
    [
        initThemeToggle,
        initDataTablesLanguage,
        bindConfirmForms,
        labelCharts
    ].forEach(function (initializer) {
        try {
            initializer();
        } catch (error) {
            if (window.console && console.warn) {
                console.warn('Bookify initializer failed:', error);
            }
        }
    });
})();
