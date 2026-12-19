/*
 * Public site navigation.
 *
 * The hamburger lives in the shared layout, so its behaviour must live here too
 * (it used to be defined only on Home/Index, which left the menu unusable on
 * every other page).
 *
 * Behaviour: toggle the off-canvas menu, keep aria-expanded in sync, close on
 * Escape (returning focus to the button), close on an outside click, close when
 * a link is followed, and lock background scrolling while it is open.
 */
(function () {
    'use strict';

    var DESKTOP = '(min-width: 992px)';

    function init() {
        var hamburger = document.querySelector('.hamburger');
        var menu = document.getElementById('main-nav');
        if (!hamburger || !menu) {
            return;
        }

        function isOpen() {
            return menu.classList.contains('open');
        }

        function setOpen(open) {
            menu.classList.toggle('open', open);
            hamburger.setAttribute('aria-expanded', open ? 'true' : 'false');
            document.body.classList.toggle('nav-open', open);
        }

        hamburger.addEventListener('click', function (event) {
            event.stopPropagation();
            setOpen(!isOpen());
        });

        menu.addEventListener('click', function (event) {
            if (event.target.closest('a')) {
                setOpen(false);
            }
        });

        document.addEventListener('click', function (event) {
            if (!isOpen()) {
                return;
            }
            if (menu.contains(event.target) || hamburger.contains(event.target)) {
                return;
            }
            setOpen(false);
        });

        document.addEventListener('keydown', function (event) {
            if (event.key === 'Escape' && isOpen()) {
                setOpen(false);
                hamburger.focus();
            }
        });

        // Leaving mobile width while the menu is open must not leave the page
        // scrolled-locked.
        var desktop = window.matchMedia(DESKTOP);
        var onBreakpointChange = function (event) {
            if (event.matches) {
                setOpen(false);
            }
        };
        if (desktop.addEventListener) {
            desktop.addEventListener('change', onBreakpointChange);
        } else if (desktop.addListener) {
            desktop.addListener(onBreakpointChange);
        }
    }

    function initUserMenus() {
        var menus = document.querySelectorAll('.user-menu');
        if (!menus.length) {
            return;
        }

        document.addEventListener('click', function (event) {
            menus.forEach(function (menu) {
                if (menu.open && !menu.contains(event.target)) {
                    menu.removeAttribute('open');
                }
            });
        });

        document.addEventListener('keydown', function (event) {
            if (event.key !== 'Escape') {
                return;
            }
            menus.forEach(function (menu) {
                if (!menu.open) {
                    return;
                }
                var summary = menu.querySelector('summary');
                menu.removeAttribute('open');
                if (summary) {
                    summary.focus();
                }
            });
        });
    }

    function initConfirmForms() {
        var body = document.body;
        var defaultTitle = body.getAttribute('data-confirm-default-title') || '';
        var acceptText = body.getAttribute('data-confirm-accept') || '';
        var cancelText = body.getAttribute('data-confirm-cancel') || '';
        var isRtl = (document.documentElement.getAttribute('dir') || '').toLowerCase() === 'rtl';

        function submitConfirmed(form) {
            // form.submit() bypasses this submit handler on purpose: the user
            // already accepted, so we must not open the dialog a second time.
            HTMLFormElement.prototype.submit.call(form);
        }

        document.addEventListener('submit', function (event) {
            var form = event.target;
            if (!form || form.tagName !== 'FORM' || !form.hasAttribute('data-confirm')) {
                return;
            }

            var message = form.getAttribute('data-confirm');
            if (!message) {
                return;
            }

            event.preventDefault();

            if (typeof window.Swal === 'undefined' || typeof window.Swal.fire !== 'function') {
                if (window.confirm(message)) {
                    submitConfirmed(form);
                }
                return;
            }

            var title = form.getAttribute('data-confirm-title') || defaultTitle;
            window.Swal.fire({
                title: title,
                text: message,
                icon: 'question',
                showCancelButton: true,
                confirmButtonText: acceptText,
                cancelButtonText: cancelText,
                reverseButtons: isRtl
            }).then(function (result) {
                if (result && (result.isConfirmed || result.value)) {
                    submitConfirmed(form);
                }
            });
        });
    }

    function initThemeToggle() {
        var toggle = document.getElementById('themeToggle');
        if (!toggle) {
            return;
        }

        var icon = toggle.querySelector('i');
        var STORAGE_KEY = 'bookify-theme';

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
                localStorage.setItem(STORAGE_KEY, next);
            } catch (e) {
                /* Storage unavailable (private mode); the theme still applies to this page. */
            }
            render();
        });

        // Sync the icon/aria state with the theme the bootstrap script already applied.
        render();
    }

    function start() {
        init();
        initUserMenus();
        initConfirmForms();
        initThemeToggle();
    }

    if (document.readyState === 'loading') {
        document.addEventListener('DOMContentLoaded', start);
    } else {
        start();
    }
})();
