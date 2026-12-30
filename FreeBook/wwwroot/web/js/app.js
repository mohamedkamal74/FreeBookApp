/*
 * Bookify shared UI helpers.
 *
 * Loaded once by the public, auth and member layouts. Owns the theme toggle
 * (moved out of nav.js so it is not bound twice), jQuery antiforgery headers,
 * toasts, opt-in button loading states, password visibility toggles, the
 * hash-aware active state for section navigation, AJAX catalog filtering and
 * member actions, and the [data-ajax-container] skeleton.
 */
(function () {
    'use strict';

    var THEME_KEY = 'bookify-theme';

    function initThemeToggle() {
        var toggle = document.getElementById('themeToggle');
        if (!toggle) {
            return;
        }

        var icon = toggle.querySelector('i');

        function isDark() {
            return document.documentElement.getAttribute('data-theme') === 'dark';
        }

        function render() {
            var dark = isDark();
            if (icon) {
                icon.className = dark ? 'fas fa-sun' : 'fas fa-moon';
            }
            toggle.setAttribute('aria-pressed', dark ? 'true' : 'false');
        }

        toggle.addEventListener('click', function () {
            var next = isDark() ? 'light' : 'dark';
            document.documentElement.setAttribute('data-theme', next);
            try {
                localStorage.setItem(THEME_KEY, next);
            } catch (e) {
                /* Storage unavailable (private mode); the theme still applies to this page. */
            }
            render();
        });

        // Sync the icon/aria state with the theme the bootstrap script already applied.
        render();
    }

    function getAntiforgeryToken() {
        var meta = document.querySelector('meta[name="request-verification-token"]');
        return meta ? meta.getAttribute('content') : '';
    }

    function initAntiforgery() {
        if (!window.jQuery) {
            return;
        }

        window.jQuery.ajaxPrefilter(function (options, originalOptions, jqXHR) {
            var method = (options.type || options.method || 'GET').toUpperCase();
            if (method !== 'GET' && method !== 'HEAD' && method !== 'OPTIONS') {
                var token = getAntiforgeryToken();
                if (token) {
                    jqXHR.setRequestHeader('RequestVerificationToken', token);
                }
            }
        });
    }

    function toast(message, variant, title) {
        var region = document.getElementById('bkToastRegion');
        if (!region || (!message && !title)) {
            return null;
        }

        var alert = document.createElement('div');
        alert.className = 'alert alert-' + (variant || 'info') + ' bk-toast';
        alert.setAttribute('role', 'status');

        if (title) {
            var heading = document.createElement('strong');
            heading.className = 'd-block';
            heading.textContent = title;
            alert.appendChild(heading);
        }
        if (message) {
            alert.appendChild(document.createTextNode(message));
        }

        region.appendChild(alert);

        window.setTimeout(function () {
            if (alert.parentNode) {
                alert.parentNode.removeChild(alert);
            }
        }, 5000);

        return alert;
    }

    function getAjaxErrorText() {
        var body = document.body;
        return (body && body.getAttribute('data-ajax-error'))
            || 'The request could not be completed. Please try again.';
    }

    function redirectToLogin() {
        var returnUrl = window.location.pathname + window.location.search + window.location.hash;
        window.location.href = '/Admin/Accounts/Login?ReturnUrl=' + encodeURIComponent(returnUrl);
    }

    function initPasswordToggles() {
        var toggles = document.querySelectorAll('[data-password-toggle]');
        toggles.forEach(function (button) {
            var target = document.getElementById(button.getAttribute('data-password-toggle'));
            if (!target) {
                return;
            }

            var icon = button.querySelector('i');
            var showLabel = button.getAttribute('data-label-show')
                || button.getAttribute('aria-label')
                || 'Show password';
            var hideLabel = button.getAttribute('data-label-hide') || showLabel;

            function render() {
                var visible = target.type === 'text';
                var label = visible ? hideLabel : showLabel;
                button.setAttribute('aria-label', label);
                button.setAttribute('title', label);
                button.setAttribute('aria-pressed', visible ? 'true' : 'false');
                if (icon) {
                    icon.className = visible ? 'fas fa-eye-slash' : 'fas fa-eye';
                }
            }

            button.addEventListener('click', function () {
                target.type = target.type === 'password' ? 'text' : 'password';
                render();
                target.focus();
            });

            render();
        });
    }

    function initButtonLoading() {
        document.addEventListener('submit', function (event) {
            var form = event.target;
            if (!form || form.tagName !== 'FORM'
                || form.hasAttribute('data-confirm')
                || form.hasAttribute('data-ajax-form')) {
                return;
            }

            var button = form.querySelector('button[type="submit"][data-loading]');
            if (!button || button.disabled) {
                return;
            }

            // Defer so validation handlers get a chance to stop the submission.
            window.setTimeout(function () {
                if (!form.isConnected) {
                    return;
                }
                button.disabled = true;
                button.classList.add('is-loading');
            }, 0);
        });
    }

    function initHashNav() {
        var links = Array.prototype.slice.call(document.querySelectorAll('[data-bk-nav-hash]'));
        if (!links.length) {
            return;
        }

        var navLinks = Array.prototype.slice.call(document.querySelectorAll('.main-nav-list a'));
        navLinks.forEach(function (link) {
            if (link.classList.contains('active')) {
                link.dataset.bkNavInitial = 'true';
            }
        });

        function sync() {
            var hash = (window.location.hash || '').replace(/^#/, '');
            var matched = false;

            links.forEach(function (link) {
                var matches = !!hash
                    && link.getAttribute('data-bk-nav-hash') === hash
                    && link.pathname === window.location.pathname;
                link.classList.toggle('active', matches);
                if (matches) {
                    link.setAttribute('aria-current', 'page');
                    matched = true;
                } else if (link.getAttribute('aria-current') === 'page') {
                    link.removeAttribute('aria-current');
                }
            });

            if (matched) {
                navLinks.forEach(function (link) {
                    if (!link.hasAttribute('data-bk-nav-hash')) {
                        link.classList.remove('active');
                        if (link.getAttribute('aria-current') === 'page') {
                            link.removeAttribute('aria-current');
                        }
                    }
                });
            } else {
                navLinks.forEach(function (link) {
                    if (!link.hasAttribute('data-bk-nav-hash') && link.dataset.bkNavInitial === 'true') {
                        link.classList.add('active');
                        link.setAttribute('aria-current', 'page');
                    }
                });
            }
        }

        window.addEventListener('hashchange', sync);
        sync();
    }

    function initAjaxSkeleton() {
        if (!window.jQuery) {
            return;
        }

        var $ = window.jQuery;
        $(document).on('click', 'a[data-ajax-container]', function (event) {
            var link = this;
            var selector = link.getAttribute('data-ajax-container');
            var container = selector ? document.querySelector(selector) : null;
            if (!container) {
                return;
            }

            event.preventDefault();
            container.setAttribute('aria-busy', 'true');
            $.ajax({
                url: link.href,
                method: 'GET',
                headers: { 'X-Requested-With': 'XMLHttpRequest' }
            }).done(function (html) {
                container.innerHTML = html;
                $(container).trigger('bookify:ajax-loaded');
            }).always(function () {
                container.removeAttribute('aria-busy');
            });
        });
    }

    function updateNotificationBadge(count) {
        var link = document.querySelector('[data-bk-notification-link]');
        if (!link) {
            return;
        }

        var badge = link.querySelector('[data-bk-notification-badge]');
        if (count > 0) {
            if (!badge) {
                badge = document.createElement('span');
                badge.className = 'badge text-bg-danger';
                badge.setAttribute('data-bk-notification-badge', '');
                link.appendChild(badge);
            }
            badge.textContent = String(count);
        } else if (badge && badge.parentNode) {
            badge.parentNode.removeChild(badge);
        }
    }

    function refreshAjaxSection(url, selector) {
        if (!window.jQuery) {
            return;
        }

        var $ = window.jQuery;
        var target = selector ? document.querySelector(selector) : null;
        if (!target || !url) {
            return;
        }

        if (target._bkRefreshXhr) {
            var previous = target._bkRefreshXhr;
            target._bkRefreshXhr = null;
            previous.abort();
        }

        target.setAttribute('aria-busy', 'true');
        var xhr = $.ajax({
            url: url,
            method: 'GET',
            headers: { 'X-Requested-With': 'XMLHttpRequest' },
            dataType: 'html'
        });
        target._bkRefreshXhr = xhr;

        xhr.done(function (html) {
            target.innerHTML = html;
            $(target).trigger('bookify:ajax-loaded');
        }).fail(function (jqXHR, status) {
            if (status === 'abort') {
                return;
            }
            if (jqXHR.status === 401) {
                redirectToLogin();
                return;
            }
            toast(getAjaxErrorText(), 'danger');
        }).always(function () {
            if (target._bkRefreshXhr !== xhr) {
                return;
            }
            target._bkRefreshXhr = null;
            target.removeAttribute('aria-busy');
        });
    }

    function initAjaxForms() {
        if (!window.jQuery) {
            return;
        }

        var $ = window.jQuery;
        $(document).on('submit', 'form[data-ajax-form]', function (event) {
            var form = this;

            // nav.js owns the SweetAlert confirmation. Only submit after it has
            // confirmed and re-triggered the form with this flag set.
            if (form.hasAttribute('data-confirm') && form.dataset.confirmed !== 'true') {
                return;
            }

            event.preventDefault();
            if (form.dataset.ajaxBusy === 'true') {
                return;
            }

            var button = form.querySelector('button[type="submit"]');
            var targetSelector = form.getAttribute('data-ajax-target');
            form.dataset.ajaxBusy = 'true';
            if (button) {
                button.disabled = true;
                button.classList.add('is-loading');
            }

            $.ajax({
                url: form.action,
                method: 'POST',
                data: $(form).serialize(),
                dataType: 'json',
                headers: { 'X-Requested-With': 'XMLHttpRequest' }
            }).done(function (response) {
                if (!response) {
                    toast(getAjaxErrorText(), 'danger');
                    return;
                }

                if (typeof response.unreadCount === 'number') {
                    updateNotificationBadge(response.unreadCount);
                }

                toast(
                    response.message,
                    response.variant || (response.success ? 'success' : 'danger'),
                    response.title);

                if (response.success && response.refreshUrl && targetSelector) {
                    refreshAjaxSection(response.refreshUrl, targetSelector);
                }
            }).fail(function (jqXHR, status) {
                if (status === 'abort') {
                    return;
                }
                if (jqXHR.status === 401) {
                    redirectToLogin();
                    return;
                }

                var message = jqXHR.responseJSON && jqXHR.responseJSON.message
                    ? jqXHR.responseJSON.message
                    : getAjaxErrorText();
                toast(message, 'danger');
            }).always(function () {
                form.dataset.ajaxBusy = 'false';
                if (button) {
                    button.disabled = false;
                    button.classList.remove('is-loading');
                }
            });
        });
    }

    function initCatalogAjax() {
        if (!window.jQuery) {
            return;
        }

        var $ = window.jQuery;
        var pendingTimer = null;

        function getParts() {
            var section = document.querySelector('[data-catalog-section]');
            if (!section) {
                return null;
            }
            var form = section.querySelector('[data-catalog-form]');
            var results = section.querySelector('[data-catalog-results]');
            if (!form || !results) {
                return null;
            }
            return { section: section, form: form, results: results };
        }

        function clearPending() {
            if (pendingTimer) {
                window.clearTimeout(pendingTimer);
                pendingTimer = null;
            }
        }

        function setBusy(parts, busy) {
            if (busy) {
                parts.results.setAttribute('aria-busy', 'true');
                parts.section.classList.add('is-loading');
            } else {
                parts.results.removeAttribute('aria-busy');
                parts.section.classList.remove('is-loading');
            }
        }

        function loadCatalog(url) {
            var parts = getParts();
            if (!parts) {
                return;
            }

            if (parts.section._bkCatalogXhr) {
                var previous = parts.section._bkCatalogXhr;
                parts.section._bkCatalogXhr = null;
                previous.abort();
            }

            setBusy(parts, true);
            var xhr = $.ajax({
                url: url,
                method: 'GET',
                headers: { 'X-Requested-With': 'XMLHttpRequest' },
                dataType: 'html'
            });
            parts.section._bkCatalogXhr = xhr;

            xhr.done(function (html) {
                parts.results.innerHTML = html;
                $(parts.results).trigger('bookify:ajax-loaded');
            }).fail(function (jqXHR, status) {
                if (status === 'abort') {
                    return;
                }
                if (jqXHR.status === 401) {
                    redirectToLogin();
                    return;
                }
                toast(getAjaxErrorText(), 'danger');
            }).always(function () {
                if (parts.section._bkCatalogXhr !== xhr) {
                    return;
                }
                parts.section._bkCatalogXhr = null;
                setBusy(parts, false);
            });
        }

        function buildFormUrl(form) {
            var url = new URL(form.action, window.location.href);
            var formData = new FormData(form);
            var params = new URLSearchParams();
            formData.forEach(function (value, key) {
                if (typeof value === 'string' && value !== '') {
                    params.append(key, value);
                }
            });
            url.search = params.toString();
            return url;
        }

        function writeHistory(url, mode) {
            if (mode !== 'push' && mode !== 'replace') {
                return;
            }

            var next = url instanceof URL ? url : new URL(url, window.location.href);
            var currentPath = window.location.pathname + window.location.search;
            var nextPath = next.pathname + next.search;
            if (mode === 'push' && nextPath === currentPath) {
                mode = 'replace';
            }

            var target = next.pathname + next.search + next.hash;
            if (mode === 'push') {
                window.history.pushState({ catalog: true }, '', target);
            } else {
                window.history.replaceState({ catalog: true }, '', target);
            }
        }

        function syncForm(url) {
            var parts = getParts();
            if (!parts) {
                return;
            }

            var params = new URL(url, window.location.href).searchParams;
            var defaults = { availableOnly: 'true', sort: 'title', pageSize: '12' };
            Array.prototype.forEach.call(parts.form.elements, function (element) {
                if (!element.name || element.type === 'submit' || element.type === 'button') {
                    return;
                }
                if (element.type === 'hidden' && element.name === '__RequestVerificationToken') {
                    return;
                }

                var value = params.get(element.name);
                if (value === null) {
                    value = Object.prototype.hasOwnProperty.call(defaults, element.name)
                        ? defaults[element.name]
                        : '';
                }

                if (element.tagName === 'SELECT') {
                    var matched = false;
                    for (var i = 0; i < element.options.length; i++) {
                        if (element.options[i].value === value) {
                            element.selectedIndex = i;
                            matched = true;
                            break;
                        }
                    }
                    if (!matched) {
                        element.selectedIndex = 0;
                    }
                } else {
                    element.value = value;
                }
            });
        }

        function submitForm(form, mode) {
            clearPending();
            var url = buildFormUrl(form);
            loadCatalog(url.href);
            writeHistory(url, mode);
        }

        $(document).on('submit', '[data-catalog-form]', function (event) {
            event.preventDefault();
            submitForm(this, 'push');
        });

        $(document).on('change', '[data-catalog-form] select', function () {
            submitForm(this.form, 'push');
        });

        $(document).on(
            'input',
            '[data-catalog-form] input[name="q"], [data-catalog-form] input[name="author"]',
            function () {
                var form = this.form;
                clearPending();
                pendingTimer = window.setTimeout(function () {
                    pendingTimer = null;
                    submitForm(form, 'replace');
                }, 350);
            });

        $(document).on('click', '[data-catalog-section] a[href]', function (event) {
            if (event.metaKey || event.ctrlKey || event.shiftKey || event.altKey) {
                return;
            }
            if (this.target && this.target !== '_self') {
                return;
            }

            var parts = getParts();
            if (!parts) {
                return;
            }

            var url = new URL(this.href, window.location.href);
            if (url.origin !== window.location.origin) {
                return;
            }

            var catalogUrl = new URL(parts.form.action, window.location.href);
            if (url.pathname !== catalogUrl.pathname) {
                return;
            }

            event.preventDefault();
            clearPending();
            loadCatalog(url.href);
            syncForm(url.href);
            writeHistory(url, 'push');
        });

        window.addEventListener('popstate', function () {
            var parts = getParts();
            if (!parts) {
                return;
            }

            var catalogUrl = new URL(parts.form.action, window.location.href);
            if (window.location.pathname !== catalogUrl.pathname) {
                return;
            }

            clearPending();
            syncForm(window.location.href);
            loadCatalog(window.location.href);
        });
    }

    function start() {
        initThemeToggle();
        initAntiforgery();
        initPasswordToggles();
        initButtonLoading();
        initHashNav();
        initAjaxSkeleton();
        initAjaxForms();
        initCatalogAjax();
    }

    window.bookifyToast = toast;
    window.bookifyGetAntiforgeryToken = getAntiforgeryToken;

    if (document.readyState === 'loading') {
        document.addEventListener('DOMContentLoaded', start);
    } else {
        start();
    }
})();
