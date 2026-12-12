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

    if (document.readyState === 'loading') {
        document.addEventListener('DOMContentLoaded', init);
    } else {
        init();
    }
})();
