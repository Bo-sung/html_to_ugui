import type { RawNode, RawSnapshot } from '../extract/types.js';
import type {
  IrNode,
  IrDocument,
  IrStyle,
  NodeType,
  Bounds,
  CornerRadius,
  AssetRefs,
} from './types.js';
import { IR_SCHEMA_VERSION } from './types.js';
import type { CollectResult } from '../resources/ResourceCollector.js';
import { isTintable } from '../resources/SvgConverter.js';
import {
  px,
  color,
  lineHeight,
  fontWeight,
  primaryFontFamily,
  textAlign,
} from '../util/css.js';
import { slug } from '../util/paths.js';
import type { WarningReporter } from '../util/WarningReporter.js';

/**
 * Reshapes the raw browser snapshot into the IR tree (spec section 7). Resolves
 * node types, parses computed styles into typed values, links asset refs from
 * the ResourceCollector, and orders children by z-index (spec section 13).
 */
export class IRBuilder {
  private handlerSeq = 0;

  constructor(
    private readonly collected: CollectResult,
    private readonly warnings: WarningReporter,
  ) {}

  build(snapshot: RawSnapshot, pageName: string): IrDocument {
    const root = this.buildNode(snapshot.root, snapshot.root.rect);
    return {
      schemaVersion: IR_SCHEMA_VERSION,
      pageName,
      sourceUrl: snapshot.url,
      viewport: snapshot.viewport,
      generatedAt: new Date().toISOString(),
      root,
    };
  }

  private buildNode(node: RawNode, parentRect: { x: number; y: number }): IrNode {
    const type = this.decideType(node);
    const bounds: Bounds = {
      x: round(node.rect.x - parentRect.x),
      y: round(node.rect.y - parentRect.y),
      width: round(node.rect.width),
      height: round(node.rect.height),
    };

    const refs = this.collected.nodeRefs.get(node.nodeId) ?? {};
    const assetRefs: AssetRefs = {
      sprite: refs.sprite ?? null,
      backgroundImage: refs.backgroundImage ?? null,
      font: refs.font ?? null,
    };

    const ir: IrNode = {
      id: `node_${node.nodeId}`,
      name: this.nameFor(node, type),
      tag: node.tag,
      type,
      classList: node.classList,
      bounds,
      style: this.buildStyle(node),
      assetRefs,
      clickable: node.clickable,
      children: [],
    };

    this.attachTypeData(ir, node, type);

    // Recurse, then order by z-index (stable on DOM order).
    const childIr = node.children
      .filter((c) => !c.hidden)
      .map((c, i) => ({ ir: this.buildNode(c, node.rect), z: parseZ(c), order: i }));
    childIr.sort((a, b) => (a.z - b.z) || (a.order - b.order));
    ir.children = childIr.map((c) => c.ir);

    // Synthesize a text child for controls/containers whose label is direct text.
    if ((type === 'button') && node.text && ir.children.length === 0) {
      ir.children.push(this.syntheticText(node, bounds));
    }
    return ir;
  }

  private decideType(node: RawNode): NodeType {
    const tag = node.tag;
    if (tag === 'img') return 'image';
    if (tag === 'svg') return 'svg';
    if (tag === 'textarea') return 'textarea';
    if (tag === 'select') return 'dropdown';
    if (tag === 'input') {
      const t = (node.attributes['type'] || 'text').toLowerCase();
      if (['button', 'submit', 'reset'].includes(t)) return 'button';
      return 'input';
    }
    if (tag === 'button') return 'button';
    if (tag === 'a' && node.clickable) return 'button';
    if (node.scrollable) return 'scroll';
    if (node.text && node.children.length === 0) return 'text';
    return 'container';
  }

  private buildStyle(node: RawNode): IrStyle {
    const s = node.style;
    const fontSize = px(s.fontSize, 16);
    const style: IrStyle = {
      color: color(s.color),
      backgroundColor: color(s.backgroundColor),
      opacity: clamp01(parseFloat(s.opacity) || 1),
      borderRadius: this.cornerRadius(node),
      borderWidth: px(s.borderTopWidth),
      borderColor: s.borderStyle !== 'none' ? color(s.borderTopColor) : null,
      fontFamily: primaryFontFamily(s.fontFamily),
      fontSize,
      fontWeight: fontWeight(s.fontWeight),
      fontStyle: s.fontStyle.includes('italic') ? 'italic' : 'normal',
      lineHeight: lineHeight(s.lineHeight, fontSize),
      textAlign: textAlign(s.textAlign),
      zIndex: parseZ(node),
      overflow: s.overflow,
      boxShadow: s.boxShadow && s.boxShadow !== 'none' ? s.boxShadow : null,
    };
    if (style.boxShadow) this.warnings.unsupported('box-shadow (approximated)', `node_${node.nodeId}`);
    if (s.backgroundImage.includes('gradient')) this.warnings.unsupported('gradient background', `node_${node.nodeId}`);
    if (s.transform && s.transform !== 'none') this.warnings.unsupported('transform', `node_${node.nodeId}`);
    return style;
  }

  private cornerRadius(node: RawNode): CornerRadius | null {
    const s = node.style;
    const tl = px(s.borderTopLeftRadius);
    const tr = px(s.borderTopRightRadius);
    const br = px(s.borderBottomRightRadius);
    const bl = px(s.borderBottomLeftRadius);
    if (tl === 0 && tr === 0 && br === 0 && bl === 0) return null;
    return { topLeft: tl, topRight: tr, bottomRight: br, bottomLeft: bl };
  }

  private attachTypeData(ir: IrNode, node: RawNode, type: NodeType): void {
    if (type === 'text') {
      ir.text = {
        text: node.text ?? '',
        lineHeight: ir.style.lineHeight ?? null,
        letterSpacing: px(node.style.letterSpacing),
      };
    }

    if ((type === 'image' || type === 'svg') && ir.assetRefs.sprite) {
      const isSvg = type === 'svg';
      const tintable = isSvg && node.svgMarkup ? isTintable(node.svgMarkup) : false;
      ir.image = {
        preserveAspect: objectFitPreserves(node.attributes['style'] ?? '', node.tag),
        backgroundSize: null,
        backgroundPosition: null,
        tintColor: tintable ? ir.style.color ?? null : null,
        isSvg,
        isTintable: tintable,
      };
    }

    // Background image on any node behaves like an image fill.
    if (ir.assetRefs.backgroundImage) {
      ir.image = {
        ...(ir.image ?? { isSvg: false, isTintable: false, tintColor: null }),
        preserveAspect: node.style.backgroundSize.includes('contain'),
        backgroundSize: node.style.backgroundSize,
        backgroundPosition: node.style.backgroundPosition,
      } as IrNode['image'];
      if (node.style.backgroundRepeat && !node.style.backgroundRepeat.startsWith('no-repeat')) {
        this.warnings.unsupported('background-repeat', ir.id);
      }
    }

    if (type === 'button') {
      const normal = ir.style.backgroundColor ?? null;
      ir.button = {
        normalColor: normal,
        hoverColor: null,
        pressedColor: null,
        disabledColor: null,
        onClickHandlerName: this.handlerName(node),
      };
    }

    if (type === 'input' || type === 'textarea') {
      ir.input = {
        multiline: type === 'textarea',
        placeholder: node.attributes['placeholder'] ?? null,
        inputType: node.attributes['type'] ?? 'text',
        value: node.attributes['value'] ?? null,
      };
    }

    if (type === 'scroll') {
      ir.scroll = {
        horizontal: node.style.overflowX === 'scroll' || node.style.overflowX === 'auto',
        vertical: node.style.overflowY === 'scroll' || node.style.overflowY === 'auto',
        contentSize: { width: round(node.rect.width), height: round(node.rect.height) },
      };
    }
  }

  private syntheticText(node: RawNode, parentBounds: Bounds): IrNode {
    return {
      id: `node_${node.nodeId}_label`,
      name: 'Label',
      tag: '#text',
      type: 'text',
      classList: [],
      bounds: { x: 0, y: 0, width: parentBounds.width, height: parentBounds.height },
      style: this.buildStyle(node),
      assetRefs: { font: this.collected.nodeRefs.get(node.nodeId)?.font ?? null, sprite: null, backgroundImage: null },
      clickable: false,
      text: { text: node.text ?? '', lineHeight: lineHeight(node.style.lineHeight, px(node.style.fontSize, 16)) },
      children: [],
    };
  }

  private handlerName(node: RawNode): string | null {
    const onclick = node.attributes['onclick'];
    if (onclick) {
      const m = /([A-Za-z_$][\w$]*)\s*\(/.exec(onclick);
      if (m) return capitalize(m[1]);
    }
    if (node.clickable) {
      // Derive a stable-ish name from id/text, else a sequence.
      const hint = node.id || node.text || `Action${this.handlerSeq++}`;
      return capitalize(slug(hint).replace(/_(\w)/g, (_, c) => c.toUpperCase()).replace(/_/g, ''));
    }
    return null;
  }

  private nameFor(node: RawNode, type: NodeType): string {
    if (node.id) return node.id;
    if (node.classList.length) return `${node.tag}.${node.classList[0]}`;
    if (type === 'text' && node.text) return `Text_${node.text.slice(0, 16).trim()}`;
    return `${node.tag}_${node.nodeId}`;
  }
}

function parseZ(node: RawNode): number {
  const z = parseInt(node.style.zIndex, 10);
  return Number.isFinite(z) ? z : 0;
}
function round(n: number): number {
  return Math.round(n * 100) / 100;
}
function clamp01(n: number): number {
  return Math.max(0, Math.min(1, n));
}
function capitalize(s: string): string {
  return s ? s[0].toUpperCase() + s.slice(1) : s;
}
function objectFitPreserves(inlineStyle: string, tag: string): boolean {
  if (tag === 'img') {
    if (/object-fit\s*:\s*contain/i.test(inlineStyle)) return true;
    if (/object-fit\s*:\s*cover/i.test(inlineStyle)) return false;
    return true; // <img> default keeps intrinsic ratio
  }
  return false;
}
