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
        var forms = document.querySelectorAll('form[data-confirm]');
        if (!forms.length) {
            return;
        }

        var modalElement = document.getElementById('confirmActionModal');
        var $modal = modalElement && window.jQuery ? window.jQuery(modalElement) : null;
        var useModal = $modal && typeof $modal.modal === 'function';
        var titleElement = document.getElementById('confirmActionTitle');
        var messageElement = document.getElementById('confirmActionMessage');
        var acceptButton = document.getElementById('confirmActionAccept');
        var defaultTitle = modalElement ? modalElement.getAttribute('data-default-title') || '' : '';
        var pendingForm = null;

        function submitConfirmed(form) {
            form.dataset.confirmed = 'true';
            if (typeof form.requestSubmit === 'function') {
                form.requestSubmit();
            } else {
                form.submit();
            }
        }

        if (useModal) {
            $modal.on('hidden.bs.modal', function () {
                pendingForm = null;
                if (titleElement) {
                    titleElement.textContent = defaultTitle;
                }
                if (messageElement) {
                    messageElement.textContent = '';
                }
            });

            if (acceptButton) {
                acceptButton.addEventListener('click', function () {
                    var form = pendingForm;
                    pendingForm = null;
                    $modal.modal('hide');
                    if (form) {
                        submitConfirmed(form);
                    }
                });
            }
        }

        forms.forEach(function (form) {
            form.addEventListener('submit', function (event) {
                if (form.dataset.confirmed === 'true') {
                    delete form.dataset.confirmed;
                    return;
                }

                var message = form.getAttribute('data-confirm');
                if (!message) {
                    return;
                }

                event.preventDefault();
                if (!useModal) {
                    if (window.confirm(message)) {
                        submitConfirmed(form);
                    }
                    return;
                }

                pendingForm = form;
                if (titleElement) {
                    titleElement.textContent =
                        form.getAttribute('data-confirm-title') || defaultTitle;
                }
                if (messageElement) {
                    messageElement.textContent = message;
                }
                $modal.modal('show');
            });
        });
    }

    function start() {
        init();
        initUserMenus();
        initConfirmForms();
    }

    if (document.readyState === 'loading') {
        document.addEventListener('DOMContentLoaded', start);
    } else {
        start();
    }
})();
