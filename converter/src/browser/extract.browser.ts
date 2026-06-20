/**
 * Runs *inside the browser page context* via `page.evaluate(extractSnapshot)`.
 *
 * CONSTRAINTS: this function is serialized with `Function.prototype.toString`,
 * so it must be fully self-contained — no references to module-scope imports or
 * values. All helpers are declared inside. Type-only imports are erased at
 * compile time and are safe.
 */
import type {
  RawSnapshot,
  RawNode,
  RawComputedStyle,
  RawFontFace,
} from '../extract/types.js';

export function extractSnapshot(): RawSnapshot {
  let nextId = 1;

  const absUrl = (value: string, base?: string): string => {
    try {
      return new URL(value, base ?? document.baseURI).href;
    } catch {
      return value;
    }
  };

  // Extract the first url(...) from a CSS value, resolved to absolute.
  const firstCssUrl = (value: string): string | null => {
    if (!value || value === 'none') return null;
    const m = /url\(\s*(['"]?)([^'")]+)\1\s*\)/i.exec(value);
    if (!m) return null;
    return absUrl(m[2]);
  };

  const pickStyle = (cs: CSSStyleDeclaration): RawComputedStyle => ({
    display: cs.display,
    position: cs.position,
    overflow: cs.overflow,
    overflowX: cs.overflowX,
    overflowY: cs.overflowY,
    zIndex: cs.zIndex,
    opacity: cs.opacity,
    color: cs.color,
    backgroundColor: cs.backgroundColor,
    backgroundImage: cs.backgroundImage,
    backgroundSize: cs.backgroundSize,
    backgroundPosition: cs.backgroundPosition,
    backgroundRepeat: cs.backgroundRepeat,
    fontFamily: cs.fontFamily,
    fontSize: cs.fontSize,
    fontWeight: cs.fontWeight,
    fontStyle: cs.fontStyle,
    lineHeight: cs.lineHeight,
    textAlign: cs.textAlign,
    letterSpacing: cs.letterSpacing,
    whiteSpace: cs.whiteSpace,
    textTransform: cs.textTransform,
    borderTopLeftRadius: cs.borderTopLeftRadius,
    borderTopRightRadius: cs.borderTopRightRadius,
    borderBottomLeftRadius: cs.borderBottomLeftRadius,
    borderBottomRightRadius: cs.borderBottomRightRadius,
    borderTopWidth: cs.borderTopWidth,
    borderTopColor: cs.borderTopColor,
    borderStyle: cs.borderStyle,
    paddingTop: cs.paddingTop,
    paddingRight: cs.paddingRight,
    paddingBottom: cs.paddingBottom,
    paddingLeft: cs.paddingLeft,
    marginTop: cs.marginTop,
    marginRight: cs.marginRight,
    marginBottom: cs.marginBottom,
    marginLeft: cs.marginLeft,
    boxShadow: cs.boxShadow,
    transform: cs.transform,
    visibility: cs.visibility,
    fill: cs.fill,
    stroke: cs.stroke,
  });

  // Direct (non-recursive) text owned by this element, trimmed.
  const directText = (el: Element): string => {
    let out = '';
    el.childNodes.forEach((n) => {
      if (n.nodeType === Node.TEXT_NODE) out += n.textContent ?? '';
    });
    return out.replace(/\s+/g, ' ').trim();
  };

  const isClickable = (el: Element, cs: CSSStyleDeclaration): boolean => {
    const tag = el.tagName.toLowerCase();
    if (tag === 'button' || tag === 'a') return true;
    if (tag === 'input') {
      const t = (el.getAttribute('type') || '').toLowerCase();
      if (t === 'button' || t === 'submit' || t === 'reset' || t === 'checkbox' || t === 'radio') {
        return true;
      }
    }
    if (el.hasAttribute('onclick')) return true;
    if ((el.getAttribute('role') || '').toLowerCase() === 'button') return true;
    if (cs.cursor === 'pointer' && tag !== 'body' && tag !== 'html') return true;
    return false;
  };

  const isScrollable = (el: Element, cs: CSSStyleDeclaration): boolean => {
    const oy = cs.overflowY;
    const ox = cs.overflowX;
    const scrollableY = (oy === 'scroll' || oy === 'auto') && el.scrollHeight > el.clientHeight + 1;
    const scrollableX = (ox === 'scroll' || ox === 'auto') && el.scrollWidth > el.clientWidth + 1;
    return scrollableY || scrollableX;
  };

  const resolveImgSrc = (el: Element): string | null => {
    const img = el as HTMLImageElement;
    if (img.currentSrc) return absUrl(img.currentSrc);
    const src = el.getAttribute('src');
    if (src) return absUrl(src);
    const srcset = el.getAttribute('srcset');
    if (srcset) {
      const first = srcset.split(',')[0]?.trim().split(/\s+/)[0];
      if (first) return absUrl(first);
    }
    return null;
  };

  // SVG paint properties to inline so the icon rasterizes faithfully when the
  // converter renders its markup standalone (without the page CSS). Resolves
  // currentColor, fill:none, stroke, opacity, gradients, etc.
  const SVG_PAINT = [
    'fill', 'fill-opacity', 'fill-rule', 'stroke', 'stroke-width', 'stroke-linecap',
    'stroke-linejoin', 'stroke-dasharray', 'stroke-dashoffset', 'stroke-miterlimit',
    'stroke-opacity', 'opacity', 'color', 'stop-color', 'stop-opacity',
  ];
  const serializeSvg = (svgEl: Element): string => {
    const clone = svgEl.cloneNode(true) as Element;
    const orig = [svgEl, ...Array.from(svgEl.querySelectorAll('*'))];
    const cl = [clone, ...Array.from(clone.querySelectorAll('*'))];
    for (let i = 0; i < orig.length && i < cl.length; i++) {
      const cs = window.getComputedStyle(orig[i]);
      let style = '';
      for (const p of SVG_PAINT) {
        const v = cs.getPropertyValue(p);
        if (v) style += `${p}:${v};`;
      }
      cl[i].setAttribute('style', style + (cl[i].getAttribute('style') || ''));
    }
    return clone.outerHTML;
  };

  const buildNode = (el: Element, scrollX: number, scrollY: number): RawNode | null => {
    const tag = el.tagName.toLowerCase();
    if (tag === 'script' || tag === 'style' || tag === 'link' || tag === 'meta' || tag === 'noscript') {
      return null;
    }

    const cs = window.getComputedStyle(el);
    const rectDom = el.getBoundingClientRect();
    const rect = {
      x: rectDom.left + scrollX,
      y: rectDom.top + scrollY,
      width: rectDom.width,
      height: rectDom.height,
    };

    const hidden =
      cs.display === 'none' ||
      cs.visibility === 'hidden' ||
      cs.visibility === 'collapse' ||
      (rect.width === 0 && rect.height === 0);

    const attributes: Record<string, string> = {};
    for (const a of Array.from(el.attributes)) attributes[a.name] = a.value;

    const isSvg = tag === 'svg';
    const text = isSvg ? null : directText(el);

    const node: RawNode = {
      nodeId: nextId++,
      tag,
      id: el.id || '',
      classList: Array.from(el.classList),
      text: text && text.length > 0 ? text : null,
      attributes,
      rect,
      style: pickStyle(cs),
      src: tag === 'img' ? resolveImgSrc(el) : null,
      href: tag === 'a' ? absUrl(el.getAttribute('href') || '') : null,
      backgroundImageUrl: firstCssUrl(cs.backgroundImage),
      svgMarkup: isSvg ? serializeSvg(el) : null,
      clickable: isClickable(el, cs),
      scrollable: isScrollable(el, cs),
      hidden,
      children: [],
    };

    // Do not descend into svg (captured as markup) or replaced elements.
    if (!isSvg && tag !== 'img' && tag !== 'input' && tag !== 'textarea' && tag !== 'select') {
      for (const child of Array.from(el.children)) {
        const cn = buildNode(child, scrollX, scrollY);
        if (cn) node.children.push(cn);
      }
    }
    return node;
  };

  const collectFontFaces = (): RawFontFace[] => {
    const faces: RawFontFace[] = [];
    const unquote = (s: string) => s.trim().replace(/^['"]|['"]$/g, '');
    for (const sheet of Array.from(document.styleSheets)) {
      let rules: CSSRuleList | null = null;
      try {
        rules = sheet.cssRules;
      } catch {
        continue; // CORS-protected stylesheet
      }
      if (!rules) continue;
      const base = sheet.href || document.baseURI;
      for (const rule of Array.from(rules)) {
        if (rule.constructor.name !== 'CSSFontFaceRule') continue;
        const r = rule as CSSFontFaceRule;
        const family = unquote(r.style.getPropertyValue('font-family'));
        const weight = r.style.getPropertyValue('font-weight') || '400';
        const fstyle = r.style.getPropertyValue('font-style') || 'normal';
        const srcRaw = r.style.getPropertyValue('src');
        const sources: { url: string; format: string | null }[] = [];
        const re = /url\(\s*(['"]?)([^'")]+)\1\s*\)(?:\s*format\(\s*(['"]?)([^'")]+)\3\s*\))?/gi;
        let m: RegExpExecArray | null;
        while ((m = re.exec(srcRaw)) !== null) {
          sources.push({ url: absUrl(m[2], base), format: m[4] ? m[4].toLowerCase() : null });
        }
        const unicodeRange = r.style.getPropertyValue('unicode-range') || null;
        if (family && sources.length) faces.push({ fontFamily: family, fontWeight: weight, fontStyle: fstyle, sources, unicodeRange });
      }
    }
    return faces;
  };

  // URLs of stylesheets we could not read in-page (cross-origin). Parsed Node-side.
  const collectExternalStylesheets = (): string[] => {
    const urls = new Set<string>();
    for (const sheet of Array.from(document.styleSheets)) {
      try {
        // Touching cssRules throws for cross-origin sheets.
        void sheet.cssRules;
      } catch {
        if (sheet.href) urls.add(sheet.href);
      }
    }
    return Array.from(urls);
  };

  const collectCssVariables = (): Record<string, string> => {
    const names = new Set<string>();
    for (const sheet of Array.from(document.styleSheets)) {
      let rules: CSSRuleList | null = null;
      try {
        rules = sheet.cssRules;
      } catch {
        continue;
      }
      if (!rules) continue;
      for (const rule of Array.from(rules)) {
        if (rule.constructor.name !== 'CSSStyleRule') continue;
        const r = rule as CSSStyleRule;
        for (let i = 0; i < r.style.length; i++) {
          const prop = r.style.item(i);
          if (prop.startsWith('--')) names.add(prop);
        }
      }
    }
    const rootStyle = window.getComputedStyle(document.documentElement);
    const out: Record<string, string> = {};
    names.forEach((name) => {
      const v = rootStyle.getPropertyValue(name).trim();
      if (v) out[name] = v;
    });
    return out;
  };

  const scrollX = window.scrollX;
  const scrollY = window.scrollY;
  const body = document.body;
  const root = buildNode(body, scrollX, scrollY) as RawNode;

  return {
    url: location.href,
    viewport: { width: window.innerWidth, height: window.innerHeight, dpr: window.devicePixelRatio || 1 },
    scrollSize: {
      width: Math.max(document.documentElement.scrollWidth, body.scrollWidth),
      height: Math.max(document.documentElement.scrollHeight, body.scrollHeight),
    },
    root,
    fontFaces: collectFontFaces(),
    externalStylesheets: collectExternalStylesheets(),
    cssVariables: collectCssVariables(),
  };
}
