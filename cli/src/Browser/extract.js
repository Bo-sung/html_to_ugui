// In-page extraction, run via PuppeteerSharp page.EvaluateFunctionAsync<RawSnapshot>.
// Ported from converter/src/browser/extract.browser.ts. Self-contained arrow fn;
// returns a snapshot object whose keys match the C# RawSnapshot DTOs (camelCase).
() => {
  let nextId = 1;

  const absUrl = (value, base) => {
    try { return new URL(value, base || document.baseURI).href; } catch { return value; }
  };

  const firstCssUrl = (value) => {
    if (!value || value === 'none') return null;
    const m = /url\(\s*(['"]?)([^'")]+)\1\s*\)/i.exec(value);
    return m ? absUrl(m[2]) : null;
  };

  const pickStyle = (cs) => ({
    display: cs.display, position: cs.position, overflow: cs.overflow,
    overflowX: cs.overflowX, overflowY: cs.overflowY, zIndex: cs.zIndex, opacity: cs.opacity,
    color: cs.color, backgroundColor: cs.backgroundColor, backgroundImage: cs.backgroundImage,
    backgroundSize: cs.backgroundSize, backgroundPosition: cs.backgroundPosition, backgroundRepeat: cs.backgroundRepeat,
    fontFamily: cs.fontFamily, fontSize: cs.fontSize, fontWeight: cs.fontWeight, fontStyle: cs.fontStyle,
    lineHeight: cs.lineHeight, textAlign: cs.textAlign, letterSpacing: cs.letterSpacing,
    whiteSpace: cs.whiteSpace, textTransform: cs.textTransform,
    borderTopLeftRadius: cs.borderTopLeftRadius, borderTopRightRadius: cs.borderTopRightRadius,
    borderBottomLeftRadius: cs.borderBottomLeftRadius, borderBottomRightRadius: cs.borderBottomRightRadius,
    borderTopWidth: cs.borderTopWidth, borderTopColor: cs.borderTopColor, borderStyle: cs.borderStyle,
    paddingTop: cs.paddingTop, paddingRight: cs.paddingRight, paddingBottom: cs.paddingBottom, paddingLeft: cs.paddingLeft,
    marginTop: cs.marginTop, marginRight: cs.marginRight, marginBottom: cs.marginBottom, marginLeft: cs.marginLeft,
    boxShadow: cs.boxShadow, transform: cs.transform, visibility: cs.visibility,
    fill: cs.fill, stroke: cs.stroke,
  });

  const directText = (el) => {
    let out = '';
    el.childNodes.forEach((n) => { if (n.nodeType === Node.TEXT_NODE) out += n.textContent || ''; });
    return out.replace(/\s+/g, ' ').trim();
  };

  const isClickable = (el, cs) => {
    const tag = el.tagName.toLowerCase();
    if (tag === 'button' || tag === 'a') return true;
    if (tag === 'input') {
      const t = (el.getAttribute('type') || '').toLowerCase();
      if (['button', 'submit', 'reset', 'checkbox', 'radio'].includes(t)) return true;
    }
    if (el.hasAttribute('onclick')) return true;
    if ((el.getAttribute('role') || '').toLowerCase() === 'button') return true;
    if (cs.cursor === 'pointer' && tag !== 'body' && tag !== 'html') return true;
    return false;
  };

  const isScrollable = (el, cs) => {
    const oy = cs.overflowY, ox = cs.overflowX;
    const sy = (oy === 'scroll' || oy === 'auto') && el.scrollHeight > el.clientHeight + 1;
    const sx = (ox === 'scroll' || ox === 'auto') && el.scrollWidth > el.clientWidth + 1;
    return sy || sx;
  };

  const resolveImgSrc = (el) => {
    if (el.currentSrc) return absUrl(el.currentSrc);
    const src = el.getAttribute('src');
    if (src) return absUrl(src);
    const srcset = el.getAttribute('srcset');
    if (srcset) {
      const first = srcset.split(',')[0] && srcset.split(',')[0].trim().split(/\s+/)[0];
      if (first) return absUrl(first);
    }
    return null;
  };

  const SVG_PAINT = ['fill', 'fill-opacity', 'fill-rule', 'stroke', 'stroke-width', 'stroke-linecap',
    'stroke-linejoin', 'stroke-dasharray', 'stroke-dashoffset', 'stroke-miterlimit',
    'stroke-opacity', 'opacity', 'color', 'stop-color', 'stop-opacity'];
  const serializeSvg = (svgEl) => {
    const clone = svgEl.cloneNode(true);
    const orig = [svgEl, ...Array.from(svgEl.querySelectorAll('*'))];
    const cl = [clone, ...Array.from(clone.querySelectorAll('*'))];
    for (let i = 0; i < orig.length && i < cl.length; i++) {
      const cs = window.getComputedStyle(orig[i]);
      let style = '';
      for (const p of SVG_PAINT) { const v = cs.getPropertyValue(p); if (v) style += p + ':' + v + ';'; }
      cl[i].setAttribute('style', style + (cl[i].getAttribute('style') || ''));
    }
    // Ensure xmlns so the markup renders standalone (e.g. as an <img> data URL).
    if (!clone.getAttribute('xmlns')) clone.setAttribute('xmlns', 'http://www.w3.org/2000/svg');
    return clone.outerHTML;
  };

  const buildNode = (el, scrollX, scrollY) => {
    const tag = el.tagName.toLowerCase();
    if (['script', 'style', 'link', 'meta', 'noscript'].includes(tag)) return null;

    const cs = window.getComputedStyle(el);
    const r = el.getBoundingClientRect();
    const rect = { x: r.left + scrollX, y: r.top + scrollY, width: r.width, height: r.height };
    const hidden = cs.display === 'none' || cs.visibility === 'hidden' || cs.visibility === 'collapse' ||
      (rect.width === 0 && rect.height === 0);

    const attributes = {};
    for (const a of Array.from(el.attributes)) attributes[a.name] = a.value;

    const isSvg = tag === 'svg';
    const text = isSvg ? null : directText(el);

    const node = {
      nodeId: nextId++, tag, id: el.id || '', classList: Array.from(el.classList),
      text: text && text.length > 0 ? text : null, attributes, rect, style: pickStyle(cs),
      src: tag === 'img' ? resolveImgSrc(el) : null,
      href: tag === 'a' ? absUrl(el.getAttribute('href') || '') : null,
      backgroundImageUrl: firstCssUrl(cs.backgroundImage),
      svgMarkup: isSvg ? serializeSvg(el) : null,
      clickable: isClickable(el, cs), scrollable: isScrollable(el, cs), hidden, children: [],
    };

    if (!isSvg && tag !== 'img' && tag !== 'input' && tag !== 'textarea' && tag !== 'select') {
      for (const child of Array.from(el.children)) {
        const cn = buildNode(child, scrollX, scrollY);
        if (cn) node.children.push(cn);
      }
    }
    return node;
  };

  const unquote = (s) => s.trim().replace(/^['"]|['"]$/g, '');
  const collectFontFaces = () => {
    const faces = [];
    for (const sheet of Array.from(document.styleSheets)) {
      let rules = null;
      try { rules = sheet.cssRules; } catch { continue; }
      if (!rules) continue;
      const base = sheet.href || document.baseURI;
      for (const rule of Array.from(rules)) {
        if (rule.constructor.name !== 'CSSFontFaceRule') continue;
        const family = unquote(rule.style.getPropertyValue('font-family'));
        const weight = rule.style.getPropertyValue('font-weight') || '400';
        const fstyle = rule.style.getPropertyValue('font-style') || 'normal';
        const srcRaw = rule.style.getPropertyValue('src');
        const sources = [];
        const re = /url\(\s*(['"]?)([^'")]+)\1\s*\)(?:\s*format\(\s*(['"]?)([^'")]+)\3\s*\))?/gi;
        let m;
        while ((m = re.exec(srcRaw)) !== null) sources.push({ url: absUrl(m[2], base), format: m[4] ? m[4].toLowerCase() : null });
        const unicodeRange = rule.style.getPropertyValue('unicode-range') || null;
        if (family && sources.length) faces.push({ fontFamily: family, fontWeight: weight, fontStyle: fstyle, sources, unicodeRange });
      }
    }
    return faces;
  };

  const collectExternalStylesheets = () => {
    const urls = new Set();
    for (const sheet of Array.from(document.styleSheets)) {
      try { void sheet.cssRules; } catch { if (sheet.href) urls.add(sheet.href); }
    }
    return Array.from(urls);
  };

  const collectCssVariables = () => {
    const names = new Set();
    for (const sheet of Array.from(document.styleSheets)) {
      let rules = null;
      try { rules = sheet.cssRules; } catch { continue; }
      if (!rules) continue;
      for (const rule of Array.from(rules)) {
        if (rule.constructor.name !== 'CSSStyleRule') continue;
        for (let i = 0; i < rule.style.length; i++) {
          const prop = rule.style.item(i);
          if (prop.startsWith('--')) names.add(prop);
        }
      }
    }
    const rootStyle = window.getComputedStyle(document.documentElement);
    const out = {};
    names.forEach((name) => { const v = rootStyle.getPropertyValue(name).trim(); if (v) out[name] = v; });
    return out;
  };

  const scrollX = window.scrollX, scrollY = window.scrollY;
  const body = document.body;
  const root = buildNode(body, scrollX, scrollY);
  return {
    url: location.href,
    viewport: { width: window.innerWidth, height: window.innerHeight, dpr: window.devicePixelRatio || 1 },
    scrollSize: {
      width: Math.max(document.documentElement.scrollWidth, body.scrollWidth),
      height: Math.max(document.documentElement.scrollHeight, body.scrollHeight),
    },
    root, fontFaces: collectFontFaces(), externalStylesheets: collectExternalStylesheets(),
    cssVariables: collectCssVariables(),
  };
}
