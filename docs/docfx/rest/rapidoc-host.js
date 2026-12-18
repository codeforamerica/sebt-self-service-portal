(function () {
  // docfx search appends `?q=` after the fragment, but RapiDoc matches section ids exactly.
  // Strip it here: this classic script runs before the deferred RapiDoc module reads the hash.
  if (window.location.hash.indexOf('?') !== -1) {
    var cleanHash = window.location.hash.replace(/\?.*$/, '');
    window.history.replaceState(null, '', window.location.pathname + window.location.search + cleanHash);
  }

  // RapiDoc themes via attributes, not CSS variables, so copy the USWDS-mapped colors out of
  // main.css at runtime; a retheme there then carries over with no edit here.
  var COLOR_ATTRS = {
    'bg-color': '--bs-body-bg',
    'text-color': '--bs-body-color',
    'primary-color': '--bs-link-color',
    'nav-bg-color': '--bs-tertiary-bg',
  };

  // Injected into RapiDoc's shadow root, which no external stylesheet can reach.
  var SHADOW_STYLES = [
    // Grow with the page instead of clipping at one viewport and scrolling internally.
    '.body { height: auto !important; overflow: visible !important; }',
    '.main-content { height: auto !important; overflow: visible !important; }',
    // RapiDoc lets the path shrink and break mid-word, so a long summary squeezes it to a
    // few characters per line; pin it to its content width instead.
    '.endpoint-head .path { flex: 0 0 auto !important; word-break: normal !important; }',
    // Summaries can run to a paragraph: lift them to body-text size and undo RapiDoc's
    // row-wide `break-all`, which splits prose mid-word.
    '.endpoint-head .descr { flex: 1 1 auto !important;' +
      ' font-size: var(--font-size-regular) !important; line-height: 1.5 !important;' +
      ' word-break: normal !important; overflow-wrap: break-word !important; }',
  ].join('');

  function applyTheme(el) {
    var styles = getComputedStyle(document.documentElement);

    // Decide the mode from the background in force, since `data-bs-theme` can be "auto".
    el.setAttribute('theme', isDark(styles.getPropertyValue(COLOR_ATTRS['bg-color'])) ? 'dark' : 'light');

    Object.keys(COLOR_ATTRS).forEach(function (attr) {
      var value = styles.getPropertyValue(COLOR_ATTRS[attr]).trim();
      if (value) {
        el.setAttribute(attr, value);
      }
    });
  }

  // Whether a colour is dark, by relative luminance. Accepts hex (as custom properties keep
  // it) or `rgb(...)` (as computed styles report it).
  function isDark(color) {
    var rgb = toRgb(color);
    if (!rgb) {
      return false;
    }
    var channels = rgb.map(function (part) {
      var channel = part / 255;
      return channel <= 0.04045 ? channel / 12.92 : Math.pow((channel + 0.055) / 1.055, 2.4);
    });
    return 0.2126 * channels[0] + 0.7152 * channels[1] + 0.0722 * channels[2] < 0.5;
  }

  function toRgb(color) {
    var value = (color || '').trim();

    var hex = value.match(/^#([0-9a-f]{3}|[0-9a-f]{6})$/i);
    if (hex) {
      var digits = hex[1];
      if (digits.length === 3) {
        digits = digits[0] + digits[0] + digits[1] + digits[1] + digits[2] + digits[2];
      }
      return [
        parseInt(digits.slice(0, 2), 16),
        parseInt(digits.slice(2, 4), 16),
        parseInt(digits.slice(4, 6), 16),
      ];
    }

    var parts = value.match(/-?\d+(\.\d+)?/g);
    return parts && parts.length >= 3 ? parts.slice(0, 3).map(Number) : null;
  }

  function injectFlowStyles(el) {
    if (!el.shadowRoot || el.shadowRoot.getElementById('rest-flow-styles')) {
      return;
    }
    var style = document.createElement('style');
    style.id = 'rest-flow-styles';
    style.textContent = SHADOW_STYLES;
    el.shadowRoot.appendChild(style);
  }

  var el = document.querySelector('rapi-doc');
  if (!el) {
    return;
  }

  applyTheme(el);
  new MutationObserver(function () {
    applyTheme(el);
  }).observe(document.documentElement, { attributes: true, attributeFilter: ['data-bs-theme'] });

  // The shadow root exists only once the ~800KB module upgrades the element, so wait on its
  // definition; `spec-loaded` re-applies after any rebuild of the shadow tree.
  customElements.whenDefined('rapi-doc').then(function () {
    injectFlowStyles(el);
    applyTheme(el);
  });
  el.addEventListener('spec-loaded', function () {
    injectFlowStyles(el);
  });
})();
