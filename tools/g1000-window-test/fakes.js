'use strict';
// A small G1000 for the reader's tests: the published source's two control systems, cut down to
// the parts coherent-da40-g1000-agent.js calls (microsoft/msfs-avionics-mirror: ScrollController,
// UiControl, UiControlGroup, HardwareUiControl, GenericNumberInput, InputComponent, SelectControl,
// ConstraintSelector). The focus rules are the source's own: gotoIndex lands on the NEXT control
// that can take the cursor, focus() moves the whole path, a disabled control refuses it, and an
// empty reference throws when its instance is read. Every fake records the events it receives.
const fs = require('fs');
const path = require('path');
const { JSDOM } = require('jsdom');

const AGENT = fs.readFileSync(path.join(__dirname, '..', '..', 'MSFSBlindAssist', 'Resources',
  'coherent-da40-g1000-agent.js'), 'utf8');

const HIDE = 'hide-element', FOCUS = 'highlight-select';

/** An FSComponent reference. Empty, it throws, as this G1000's does. */
function ref(instance) {
  return {
    _i: instance === undefined ? null : instance,
    get instance() { if (this._i === null) throw new Error('Instance was null.'); return this._i; },
    set instance(v) { this._i = v; },
    getOrDefault() { return this._i; }
  };
}

function subject(v) {
  const subs = [];
  return { get: () => v, set(n) { if (n !== v) { v = n; subs.forEach(f => f(n)); } }, sub(f) { subs.push(f); } };
}

let doc = null;
/** el('div.a.b#id', 'text' | node | [nodes]) */
function el(spec, kids) {
  const m = /^([a-z0-9]+)?((?:[.#][\w-]+)*)$/i.exec(spec);
  const n = doc.createElement(m[1] || 'div');
  (m[2].match(/[.#][\w-]+/g) || []).forEach(t => t[0] === '.' ? n.classList.add(t.slice(1)) : (n.id = t.slice(1)));
  [].concat(kids === undefined ? [] : kids).forEach(k =>
    n.appendChild(typeof k === 'string' ? doc.createTextNode(k) : k));
  return n;
}

// ------------------------------------------------------------------ the older control system

class ScrollController {
  constructor() { this.controls = []; this.isEnabled = true; this.lastFocusedIndex = 0; this.skew = 0; }
  registerCtrl(c) { this.controls.push(c); }
  getControlsCount() { return this.controls.length; }
  getIsScrollEnabled() { return this.isEnabled; }
  getFocusedUiControl() { return this.controls.find(c => c.getIsFocused()); }
  getActivatedUiControl() { return this.controls.find(c => c instanceof UiControl && c.getIsActivated()); }
  toggleScrollEnabled() {
    this.isEnabled = !this.isEnabled;
    if (this.isEnabled) { if (this.lastFocusedIndex > -1) this.gotoIndex(this.lastFocusedIndex); return; }
    const f = this.getFocusedUiControl();
    this.lastFocusedIndex = f ? this.controls.indexOf(f) : -1;
    if (f) f.blur();
  }
  gotoIndex(i) {
    i += this.skew;   // a test's page that puts the cursor elsewhere
    if (i < 0) return this.scrollTo('next', -1);
    return i < this.controls.length ? this.scrollTo('next', i - 1) : this.scrollTo('prev', this.controls.length);
  }
  gotoNext() { return this.scrollTo('next'); }
  gotoPrev() { return this.scrollTo('prev'); }
  blur() { this.controls.forEach(c => c.blur()); }
  scrollTo(dir, from) {
    if (from === undefined) from = this.controls.findIndex(c => c.getIsFocused());
    if (!this.isEnabled || !this.controls.length) return false;
    let i = from;
    do { i += dir === 'next' ? 1 : -1; } while (this.controls[i] && !this.controls[i].getIsFocusable());
    const next = this.controls[i];
    if (!next) return false;
    const now = this.getFocusedUiControl();
    if (now) now.blur();
    next.focus(dir === 'next' ? 'top' : 'bottom');
    return true;
  }
}

class UiControl {
  constructor(props, content) {
    this.props = props || {};
    this.log = [];
    this.focused = false; this.isActivated = false; this.enabled = true; this.isVisible = true;
    this.containerRef = ref(el('div' + (this.props.class ? '.' + this.props.class : ''), content || el('div')));
  }
  get element() { return this.containerRef.instance; }
  getHighlightElement() { return this.element.firstElementChild; }
  mark(on) { const h = this.getHighlightElement(); if (h) h.classList.toggle(FOCUS, on); }
  focus() { this.focused = true; this.mark(true); if (this.props.onFocused) this.props.onFocused(this); }
  blur() { this.focused = false; this.isActivated = false; this.mark(false); if (this.props.onBlurred) this.props.onBlurred(this); }
  activate() { this.isActivated = true; }
  deactivate() { this.isActivated = false; }
  getIsFocused() { return this.focused; }
  getIsActivated() { return this.isActivated; }
  getIsVisible() { return this.isVisible; }
  setIsVisible(v) { this.isVisible = v; this.element.classList.toggle(HIDE, !v); }
  setIsEnabled(v) { this.enabled = v; }
  getIsFocusable() { return this.enabled && this.isVisible; }
  onInteractionEvent(evt) {
    this.log.push(evt);
    const h = this.props['on' + evt];
    return h ? h(this) !== false : this.handle(evt);
  }
  handle() { return false; }
}

class UiControlGroup {
  constructor(props) { this.props = props || {}; this.scrollController = new ScrollController(); this.focused = false; }
  add(c) { this.scrollController.registerCtrl(c); return c; }
  focus(dir) { this.focused = true; if (dir === 'bottom') this.scrollController.gotoIndex(1e6); else this.scrollController.gotoIndex(-1); }
  blur() { this.focused = false; this.scrollController.blur(); }
  getIsFocused() { return this.focused; }
  getIsFocusable() { return this.scrollController.getControlsCount() > 0; }
  setScrollEnabled(on) { if (this.scrollController.getIsScrollEnabled() !== on) this.scrollController.toggleScrollEnabled(); }
  getHighlightElement() { return null; }
  processHEvent(evt) {
    const f = this.scrollController.getFocusedUiControl();
    if (f instanceof UiControlGroup && f.processHEvent(evt)) return true;
    const a = this.scrollController.getActivatedUiControl();
    if (a && a.onInteractionEvent(evt)) return true;
    const lower = evt === 'LowerKnobInc' || evt === 'LowerKnobDec';
    if (f instanceof UiControl && !lower && f !== a && f.onInteractionEvent(evt)) return true;
    if (lower && this.scrollController.getIsScrollEnabled()) {
      if (evt === 'LowerKnobInc' ? this.scrollController.gotoNext() : this.scrollController.gotoPrev()) return true;
    }
    return this.onInteractionEvent(evt);
  }
  onInteractionEvent() { return false; }
}

/** A list of the older system: its direct controls are its entries. */
class List extends UiControlGroup {
  constructor(entries) { super(); this._itemInstanceRefs = entries; entries.forEach(e => this.add(e)); this.element = el('div', entries.map(e => e.element)); }
}

class ActionButton extends UiControl {
  constructor(text, onEnter) { super({ text, onEnter }, el('div.action-button', typeof text === 'string' ? text : text.get())); }
  handle(evt) { if (evt === 'Enter' && this.props.onEnter) { this.props.onEnter(); return true; } return false; }
}

class SelectControl extends UiControl {
  constructor(items, value, view) {
    super({}, el('div', value));
    this.MenuItems = items; this.viewRef = view;
    this.enabled = items.length > 0;
  }
  handle(evt) {
    if (evt !== 'UpperKnobInc' && evt !== 'UpperKnobDec') return false;
    if (this.viewRef) { this.isActivated = true; this.viewRef(this); }
    return true;
  }
}

class PopoutMenuItem extends UiControl {
  constructor(text, opts) {
    const o = opts || {};
    super({ def: { action: o.action } }, el('div', el('div.popout-menu-item' + (o.dim ? '.text-disabled' : ''), el('span', text))));
    this.enabled = !o.dim; this.o = o;
  }
  getHighlightElement() { return this.element.firstElementChild.firstElementChild; }
  handle(evt) {
    if (evt === 'Enter' && this.o.action) { this.o.action(); return true; }
    if (evt === 'UpperKnobInc' && this.o.step) { this.o.step(1); return true; }
    if (evt === 'UpperKnobDec' && this.o.step) { this.o.step(-1); return true; }
    return false;
  }
}

class NumberInput extends UiControl {
  constructor(value, opts) {
    super(Object.assign({ increment: 1, dataSubject: subject(value) }, opts || {}), el('div', String(value)));
    this.props.dataSubject.sub(v => { this.element.firstElementChild.textContent = String(v); });
  }
  handle(evt) {
    const s = this.props.dataSubject;
    if (evt === 'UpperKnobInc') { s.set(s.get() + this.props.increment); return true; }
    if (evt === 'UpperKnobDec') { s.set(s.get() - this.props.increment); return true; }
    return false;
  }
}

class ArrowToggle extends UiControl {
  constructor(options, at) {
    super({ options }, el('div.arrow-toggle-container', el('div.arrow-toggle-value', options[at])));
    this.at = at;
  }
  getHighlightElement() { return this.element.querySelector('.arrow-toggle-value'); }
  handle(evt) {
    const d = evt === 'UpperKnobInc' ? 1 : evt === 'UpperKnobDec' ? -1 : 0;
    if (!d) return false;
    this.at = Math.max(0, Math.min(this.props.options.length - 1, this.at + d));
    this.getHighlightElement().textContent = this.props.options[this.at];
    return true;
  }
}

/** The timer and the ADF frequency: one control, a digit each. */
class DigitsInput extends UiControl {
  constructor(digits, separators) {
    super({});
    this.inputCtrls = digits.map(d => new NumberInput(d));
    this.accepted = null;
    const box = this.element.firstElementChild;
    this.element.flat = true;                     // the outer div is laid out with no height (measured 2026-12-29)
    this.inputCtrls.forEach((c, i) => { box.appendChild(c.element); if (separators[i]) box.appendChild(doc.createTextNode(separators[i])); });
  }
  handle(evt) {
    if (evt === 'UpperKnobInc' || evt === 'UpperKnobDec') { this.isActivated = true; return true; }
    if (evt === 'Enter' && this.isActivated) { this.accepted = this.inputCtrls.map(c => c.props.dataSubject.get()); this.isActivated = false; return true; }
    return false;
  }
}

class InputComponent extends UiControl {
  constructor(text) {
    super({ maxLength: 6 }, el('div.input-component-scroller', el('div.input-component-value')));
    this.dataEntry = { text: '', highlightIndex: 0 };
    this.setText(text || '', 0, false);
  }
  setText(v, i, emit) {
    this.dataEntry.text = v.padEnd(6, '_').substr(0, 6);
    this.dataEntry.highlightIndex = Math.max(0, i || 0);
    this.element.querySelector('.input-component-value').textContent = this.dataEntry.text;
    if (emit && this.onText) this.onText(v);
  }
  getText() { return this.dataEntry.text; }
  getRawText() { return this.dataEntry.text.replace(/_/g, ' ').trim(); }
  handle(evt) {
    if (evt === 'Enter' && this.isActivated) { this.isActivated = false; if (this.onAccept) this.onAccept(); return true; }
    return false;
  }
}

class WaypointInput extends UiControlGroup {
  constructor(text, place, name) {
    super();
    this.input = this.add(new InputComponent(text));
    this.inputComponentRef = ref(this.input);
    this.element = el('div.wpt-entry', [this.input.element, el('div.wpt-entry-location', place || ''), el('div.wpt-entry-name', name || '')]);
    this.input.textBoxRef = ref(this.input.element);
  }
}

// ------------------------------------------------------------------ the newer control system

class HardwareUiControl {
  constructor(props, children) {
    this.props = props || {};
    this._UICONTROL_ = true;
    this._isFocused = false; this._isDisabled = false; this.focusedIndex = -1;
    this.registeredControls = undefined; this.parent = undefined; this.log = [];
    (children || []).forEach(c => this.register(c));
  }
  get length() { return this.registeredControls ? this.registeredControls.length : 0; }
  get isFocused() { return this._isFocused; }
  get isDisabled() { return this._isDisabled; }
  register(c) { (this.registeredControls = this.registeredControls || []).push(c); c.parent = this; }
  getChild(i) { return this.registeredControls ? this.registeredControls[i] : undefined; }
  getFocusedIndex() { const c = this.getChild(this.focusedIndex); return c && c._isFocused ? this.focusedIndex : -1; }
  setDisabled(v) { this._isDisabled = v; if (v) this.blur(); }
  highlight() { return null; }
  mark(on) { const h = this.highlight(); if (h) h.classList.toggle(FOCUS, on); }
  canBeFocused() { return !this._isDisabled && (!this.parent || this.parent.canBeFocused()); }
  path(position, stack) {
    if (this._isDisabled) return stack;
    const depth = stack.length, kids = this.registeredControls || [];
    if (position === 'MostRecent' && kids[this.focusedIndex]) kids[this.focusedIndex].path('MostRecent', stack);
    if (stack.length === depth && position !== 'None') {
      const order = position === 'Last' ? kids.slice().reverse() : kids;
      for (const k of order) { k.path(position === 'Last' ? 'Last' : 'First', stack); if (stack.length > depth) break; }
    }
    if (!this.props.requireChildFocus || stack.length > depth) stack.push(this);
    return stack;
  }
  focus(position) {
    if (this.refuses) { const to = this.refuses; return to.focus('First'); }   // a test's control the cursor will not stay on
    if (!this.canBeFocused()) return false;
    const stack = this.path(position || 'MostRecent', []);
    if (!stack.length) return false;
    for (let p = this.parent; p; p = p.parent) stack.push(p);
    const root = stack[stack.length - 1];
    root.clearFocus();
    stack.reverse().forEach(c => {
      c._isFocused = true; c.mark(true);
      if (c.parent) c.parent.focusedIndex = c.parent.registeredControls.indexOf(c);
      if (c.props.onFocused) c.props.onFocused(c);
    });
    return true;
  }
  clearFocus() { this._isFocused = false; this.mark(false); (this.registeredControls || []).forEach(c => c.clearFocus()); }
  blur() { this.clearFocus(); }
  deepest() { let c = this; while (c.registeredControls && c.registeredControls.find(k => k._isFocused)) c = c.registeredControls.find(k => k._isFocused); return c; }
  onInteractionEvent(evt) {
    if (!this._isFocused && this.parent) return false;
    if (evt === 'LowerKnobInc' || evt === 'LowerKnobDec') return this.deepest().tryScroll(evt === 'LowerKnobInc' ? 1 : -1);
    let c = this.deepest();
    for (; c; c = c.parent) {
      c.log.push(evt);
      const h = c.props['on' + evt];
      if (c.handle(evt) || (h && h(c) !== false)) return true;
    }
    return false;
  }
  tryScroll(d) {
    const kids = this.registeredControls || [];
    for (let i = this.focusedIndex + d; i >= 0 && i < kids.length; i += d) if (kids[i].focus(d > 0 ? 'First' : 'Last')) return true;
    return this.parent ? this.parent.tryScroll(d) : false;
  }
  handle() { return false; }
}

/** A plain control drawn by one element, focused with a highlight. */
/** Its `el` is what the G1000's control holds; the fakes' own handles are symbols, which the agent cannot see. */
const ELEMENT = Symbol('element'), LIT = Symbol('lit');
class HwItem extends HardwareUiControl {
  constructor(element, props, highlightEl) { super(props); this.el = ref(element); this[LIT] = highlightEl || element; this.element = element; }
  get element() { return this[ELEMENT]; }
  set element(e) { this[ELEMENT] = e; }
  highlight() { return this[LIT]; }
}

class HwList extends HardwareUiControl {
  constructor(items, cls) {
    super({}, items);
    const content = el('div.ui-control-list-content', items.map(i => i.element));
    this.element = el('div' + (cls ? '.' + cls : ''), content);
    this.el = ref(this.element); this.itemsContainer = ref(content);
  }
  getSelectedElement() { const i = this.getFocusedIndex(); return i < 0 ? null : this.registeredControls[i].element; }
  getSelectedIndex() { return this.getFocusedIndex(); }
}

class ConstraintSelector extends HardwareUiControl {
  constructor(alt, opts) {
    super({ onRemoved: (opts && opts.onRemoved) || (() => {}) });
    this.value = alt; this.isEditing = false;
    this.digitValues = [0, 1, 2, 3, 4].map(i => ({ get: () => String(Math.floor(this.value / Math.pow(10, i)) % 10) }));
    this.element = el('span', alt > 0 ? alt + 'FT' : '_ _ _ _ _FT');
    this.el = ref(this.element);
  }
  highlight() { return this.element; }
  handle(evt) {
    if (/^\d$/.test(evt)) {
      this.value = this.isEditing ? this.value * 10 + Number(evt) : Number(evt);
      this.isEditing = true; this.element.textContent = this.value + 'FT'; return true;
    }
    if (evt === 'Enter' && this.isEditing) { this.isEditing = false; return true; }
    if (evt === 'Clr') { this.props.onRemoved(); return true; }
    return false;
  }
}

class FixInfo extends HardwareUiControl {
  constructor(name, dtk, dis, alt, props, o) {
    super(props);
    const opts = o || {};
    const nameSpan = el('span', name);
    this.nameCtl = new HwItem(nameSpan, {}, nameSpan);
    delete this.nameCtl.el;                       // the G1000's name control carries no element of its own
    this.register(this.nameCtl);
    const cells = [el('div.fix-name', nameSpan), el('div.mfd-dtk-value', dtk + '°'), el('div.mfd-dis-value', [dis, el('span.smallText', 'NM')])];
    if (alt !== undefined) {
      this.alt = new ConstraintSelector(alt, props);
      if (opts.altOff) this.alt.setDisabled(true);
      this.register(this.alt);
      cells.push(el('div.mfd-alt-value', this.alt.element));
    }
    this.element = el('div.fix-container' + (opts.active ? '.active-wpt' : ''), cells);
    this.fixEl = ref(this.element);
    this.highlightElementRef = ref(nameSpan);
  }
}

class FPLEmptyRow extends HardwareUiControl {
  constructor(on, props) {
    super(props);
    const n = el('div.fix-name', '______');
    this.element = el('div.fix-container' + (on ? '' : '.' + HIDE), n);
    this.rootEl = ref(this.element); this.nameContainerRef = ref(n);
    this.setDisabled(!on);
  }
}

class FPLHeader extends HardwareUiControl {
  constructor(name, props) { super({ onClr: props && props.onClrHeader }); this.element = el('div.header-name', el('span', name)); this.rootRef = ref(this.element); }
}

function section(id, header, legs, emptyRow, props) {
  const h = new FPLHeader(header, props);
  const list = new HwList(legs);
  if (!legs.length) list.setDisabled(true);
  const e = new FPLEmptyRow(emptyRow, props);
  const s = new HardwareUiControl({}, [h, list, e]);
  s.element = el('div#fpln-' + id, [h.element, list.element, e.element]);
  s.header = h; s.legs = legs; s.empty = e;
  return s;
}

class GenericNumberInput extends HardwareUiControl {
  constructor(value, digits, unit, opts) {
    super(Object.assign({ value: subject(value) }, opts || {}));
    this.isEditing = false; this.inputValue = value; this.unit = unit || '';
    this.digitValues = Array.from({ length: digits }, () => subject(0));
    this.signValues = [];
    this.inputGroupRef = ref(new HardwareUiControl());
    this.active = el('div.number-input-active', ''); this.inactive = el('div.number-input-inactive', '');
    this.activeRef = ref(this.active); this.inactiveRef = ref(this.inactive);
    this.element = el('div.number-input', [this.active, this.inactive]);
    this.rootRef = ref(this.element);
    this.draw();
  }
  draw() {
    this.active.style.display = this.isEditing ? '' : 'none';
    this.inactive.style.display = this.isEditing ? 'none' : '';
    this.active.textContent = String(this.inputValue).padStart(this.digitValues.length, '0') + this.unit;
    this.inactive.textContent = this.props.value.get() + this.unit;
  }
  highlight() { return this.element; }
  handle(evt) {
    if (/^\d$/.test(evt)) {
      this.inputValue = this.isEditing ? this.inputValue * 10 + Number(evt) : Number(evt);
      this.isEditing = true; this.draw(); return true;
    }
    if (evt === 'Enter' && this.isEditing) { this.isEditing = false; this.props.value.set(this.inputValue); this.draw(); return true; }
    return false;
  }
}

class DigitInput extends HardwareUiControl {
  constructor(value, props) {
    super(Object.assign({ increment: 1, value: subject(value) }, props || {}));
    this.element = el('span.digit-input', String(value)); this.rootRef = ref(this.element);
    this.displayValueSub = subject(value);
  }
  handle(evt) {
    const d = evt === 'UpperKnobInc' ? 1 : evt === 'UpperKnobDec' ? -1 : 0;
    if (!d) return false;
    this.props.value.set(this.props.value.get() + d); this.element.textContent = String(this.props.value.get());
    return true;
  }
}

/** The older system's wrapper round one control of the newer system. */
class G1000UiControlWrapper extends UiControlGroup {
  constructor(control) { super(); this.control = control; this.element = control.element; }
  getIsFocusable() { return !this.control.isDisabled; }
  focus() { this.focused = true; this.control.focus('First'); }
  blur() { this.focused = false; this.control.blur(); }
  processHEvent(evt) { return this.control.isFocused && this.control.onInteractionEvent(evt) ? true : super.processHEvent(evt); }
}

// ------------------------------------------------------------------ views, the view service, the instrument

class View extends UiControlGroup {
  constructor(key, element) { super(); this.key = key; this.viewContainerRef = ref(element); this.element = element; this.closed = 0; }
  /** The newer system's roots a page passes its events to. */
  hw() { return this.hwRoot || null; }
  setScrollEnabled(on) {
    super.setScrollEnabled(on);
    const r = this.hw();
    if (r && on && !r.isFocused) r.focus('MostRecent');
    if (r && !on) r.blur();
  }
  processHEvent(evt) {
    const r = this.hw();
    if (r && r.isFocused && r.onInteractionEvent(evt)) return true;
    return super.processHEvent(evt);
  }
  close() { this.closed++; this.service.drop(this); }
}

class ViewService {
  constructor() { this.stack = []; this.activeView = { get: () => this.top() }; this.activeViewKey = { get: () => (this.top() ? this.top().key : '') };
    this.openPageKey = { get: () => (this.page ? this.page.key : '') }; this.openPage = { get: () => this.page || null };
    this.registeredViews = new Map(); this.page = null; }
  top() { return this.stack[this.stack.length - 1] || null; }
  setPage(v) { v.service = this; this.page = v; this.stack = [v]; doc.body.appendChild(v.element); return v; }
  open(v) { v.service = this; this.stack.push(v); doc.body.appendChild(v.element); return v; }
  drop(v) { this.stack = this.stack.filter(x => x !== v); v.element.remove(); }
  closeActiveView() { const t = this.top(); if (t) t.close(); }
}

const EVENTS = { FMS_Upper_INC: 'UpperKnobInc', FMS_Upper_DEC: 'UpperKnobDec', FMS_Lower_INC: 'LowerKnobInc', FMS_Lower_DEC: 'LowerKnobDec',
  FMS_Upper_PUSH: 'UpperKnobPush', ENT_Push: 'Enter', CLR: 'Clr', DIRECTTO: 'DirectTo', MENU_Push: 'Menu', FPL_Push: 'FPL', PROC_Push: 'Proc' };

/** A page of labelled setup rows: [boxTitle, [[label, control], ...]] */
function setupPage(key, boxes) {
  const page = new View(key, el('div.mfd-page.open'));
  boxes.forEach(([title, rows]) => {
    const c = el('div.groupbox-container');
    rows.forEach(([label, ctl]) => {
      const right = typeof ctl === 'string' ? el('div', ctl) : ctl.element;
      right.classList.add('mfd-system-setup-row-right');
      c.appendChild(el('div.mfd-system-setup-row', [el('div.mfd-system-setup-row-left'),
        el('div.mfd-system-setup-row-title-right', [el('div.mfd-system-setup-row-title', label), right])]));
      if (typeof ctl !== 'string') page.add(ctl);
    });
    page.element.appendChild(el('div.groupbox', [c, el('div.groupbox-title', title)]));
  });
  return page;
}

function groupbox(title, kids) { return el('div.groupbox', [el('div.groupbox-container', kids), el('div.groupbox-title', title)]); }

/** The flight plan page; `narrow` is a second copy the page keeps and does not draw from. */
function flightPlanPage(sections, narrow) {
  const page = new View('FPLPage', el('div.mfd-page.open'));
  const build = secs => {
    const list = new HwList(secs);
    list.props.requireChildFocus = true;
    const root = new HardwareUiControl({}, [list]);
    root.element = groupbox('Active Flight Plan', el('div.mfd-fpln-container', list.element));
    return root;
  };
  if (narrow) {
    page.narrowFplRef = ref(build(narrow));
    page.narrowFplRef.instance.element.style.display = 'none';
    page.element.appendChild(page.narrowFplRef.instance.element);
  }
  page.fplRef = ref(build(sections));
  if (narrow) page.activeFplRef = page.fplRef;
  page.emptyRef = ref();                            // reading its instance throws, as on this G1000
  page.hwRoot = page.fplRef.instance;
  page.element.appendChild(page.hwRoot.element);
  page.scrollController.isEnabled = false;
  return page;
}

function messageDialog(question, buttons) {
  const v = new View('MessageDialog', el('div.popout-dialog.msgdialog.open', [el('div.msgdialog-content', question)]));
  buttons.forEach(([text, fn]) => v.element.appendChild(v.add(new ActionButton(text, fn)).element));
  v.scrollController.gotoIndex(0);
  return v;
}

/** The G1000's list of choices (ContextMenuDialog). */
function choiceList(names, at, onPick) {
  const items = names.map((n, i) => {
    const e = el('div.contextmenu-item', el('span', n));
    const item = new HwItem(e, { onEnter: () => { onPick && onPick(i); return true; } });
    delete item.el;                               // these keep no element of their own (measured 2026-12-29)
    return item;
  });
  const list = new HwList(items);
  const v = new View('ContextMenuDialog', el('div.contextmenu-dialog.open', el('div.contextmenu-background', list.element)));
  v.listRef = ref(list); v.hwRoot = list;
  items[at].focus('First');
  return v;
}

function menu(items, key) {
  const v = new View(key || 'PageMenuDialog', el('div.popout-dialog.mfd-pagemenu.open'));
  const list = new List(items);
  v.add(list); v.element.appendChild(list.element); v.listRef = ref(list);
  list.focus('top');
  return v;
}

/** Radios as the NavCom boxes draw them: [side, active, standby, {tuning, transmit, failed, ident, noSignal}]. Only a NAV radio has an ident. */
function radios(rows) {
  const box = { left: el('div.navcom-frequencies.left'), right: el('div.navcom-frequencies.right') };
  rows.forEach(([kind, active, standby, o]) => {
    const parts = [el('div.navcom-freqactive' + (o && o.transmit ? '.transmit-selected' : ''), active), el('div.navcom-freqstandby', standby)];
    if (kind === 'NAV') {
      const ident = el('div.navcom-ident', o && o.ident || '');
      if (o && o.noSignal) ident.style.display = 'none';
      parts.push(ident);
    }
    box[kind === 'NAV' ? 'left' : 'right'].appendChild(
      el('div.navcom-frequencyelement-container' + (o && o.tuning ? '.selected' : '') + (o && o.failed ? '.failed-instr' : ''), parts));
  });
  doc.body.appendChild(box.left); doc.body.appendChild(box.right);
}

/** A label ending in a star is dimmed. The light bar is in every key and drawn on one that is on (+) or off (-). */
function softkeys(labels) {
  doc.body.appendChild(el('div.softkeys-container', labels.map(l => {
    const dim = l.endsWith('*'), key = l.replace('*', ''), light = /[+-]$/.test(key) ? key.slice(-1) : '';
    return el('div.softkey-tab' + (dim ? '.text-disabled' : ''), [el('div.softkey-tab-label', light ? key.slice(0, -1) : key), el('div.softkey-tab-value'),
      el('div.softkey-tab-indicator' + (light ? '.shown' : '') + (light === '+' ? (dim ? '.indicating-dim' : '.indicating') : ''))]);
  })));
}

/** Starts a fresh page. Build the DOM after it, then call the returned object's functions. */
function start(side) {
  const dom = new JSDOM('<!doctype html><body></body>', { runScripts: 'outside-only' });
  doc = dom.window.document;
  // jsdom lays nothing out: an element has a size unless it or an ancestor is display:none.
  dom.window.Element.prototype.getBoundingClientRect = function () {
    for (let e = this; e && e.nodeType === 1; e = e.parentElement) if (e.style.display === 'none') return { left: 0, top: 0, right: 0, bottom: 0, width: 0, height: 0 };
    const h = this.flat ? 0 : 20;
    return { left: 0, top: 0, right: 100, bottom: h, width: 100, height: h };
  };
  const inst = doc.createElement(side === 'PFD' ? 'wtg1000-pfd' : 'wtg1000-mfd');
  doc.body.appendChild(inst);
  const service = new ViewService();
  inst.viewService = service;
  const keys = [];
  inst.onInteractionEvent = names => names.forEach(n => {
    keys.push(n);
    const evt = EVENTS[n.replace(/^AS1000_(MFD|PFD)_/, '')];
    const top = service.top();
    if (evt && top) top.processHEvent(evt);
  });
  dom.window.eval(AGENT);
  const agent = () => dom.window.__MSFSBA_DA40G1000;
  return {
    get A() { return agent(); },
    service, keys, window: dom.window, doc,
    /** What a reconnect, and every opening of the window, does to the page. */
    installAgain: () => dom.window.eval(AGENT),
    read: () => JSON.parse(agent().winRead()),
    act: (id, verb, text) => JSON.parse(agent().winAct(id, verb, text)),
    line: text => { const r = JSON.parse(agent().winRead()); return r.lines.concat(r.extra).find(l => l.text.indexOf(text) >= 0); },
    rows: () => JSON.parse(dom.window.__MSFSBA_DISP.scrape())
  };
}

module.exports = { ScrollController, UiControl, UiControlGroup, HardwareUiControl, List, ActionButton, SelectControl, PopoutMenuItem, NumberInput,
  ArrowToggle, DigitsInput, InputComponent, WaypointInput, HwItem, HwList, ConstraintSelector, FixInfo, FPLEmptyRow, FPLHeader, GenericNumberInput,
  DigitInput, G1000UiControlWrapper, View, ViewService, el, ref, subject, start, section, setupPage, groupbox, flightPlanPage, messageDialog, choiceList,
  menu, radios, softkeys };
