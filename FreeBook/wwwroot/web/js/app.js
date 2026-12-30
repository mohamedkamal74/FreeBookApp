/*
 * Bookify shared UI helpers.
 *
 * Loaded once by the public, auth and member layouts. Owns the theme toggle
 * (moved out of nav.js so it is not bound twice), jQuery antiforgery headers,
 * toasts, opt-in button loading states, password visibility toggles, the
 * hash-aware active state for section navigation, and the [data-ajax] skeleton.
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

    function toast(message, variant) {
        var region = document.getElementById('bkToastRegion');
        if (!region || !message) {
            return null;
        }

        var alert = document.createElement('div');
        alert.className = 'alert alert-' + (variant || 'info') + ' bk-toast';
        alert.setAttribute('role', 'status');
        alert.textContent = message;
        region.appendChild(alert);

        window.setTimeout(function () {
            if (alert.parentNode) {
                alert.parentNode.removeChild(alert);
            }
        }, 5000);

        return alert;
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
            if (!form || form.tagName !== 'FORM' || form.hasAttribute('data-confirm')) {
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

    function start() {
        initThemeToggle();
        initAntiforgery();
        initPasswordToggles();
        initButtonLoading();
        initHashNav();
        initAjaxSkeleton();
    }

    window.bookifyToast = toast;
    window.bookifyGetAntiforgeryToken = getAntiforgeryToken;

    if (document.readyState === 'loading') {
        document.addEventListener('DOMContentLoaded', start);
    } else {
        start();
    }
})();
