/**
 * Notification host keeps at most four toasts on screen.
 * Run: node --test scripts/action-banner-test.mjs
 */
import test from 'node:test';
import assert from 'node:assert/strict';

class FakeElement {
  constructor(tagName) {
    this.tagName = tagName;
    this.children = [];
    this.parent = null;
    this.className = '';
    this.textContent = '';
    this.attributes = new Map();
    this.classList = {
      add: (name) => {
        const classes = new Set(this.className.split(/\s+/).filter(Boolean));
        classes.add(name);
        this.className = [...classes].join(' ');
      }
    };
    this.listeners = new Map();
  }

  appendChild(child) {
    child.parent = this;
    this.children.push(child);
    return child;
  }

  get firstElementChild() {
    return this.children[0] ?? null;
  }

  get isConnected() {
    return this.parent !== null;
  }

  remove() {
    if (!this.parent) return;
    this.parent.children = this.parent.children.filter((child) => child !== this);
    this.parent = null;
  }

  setAttribute(name, value) {
    this.attributes.set(name, String(value));
  }

  addEventListener(type, listener) {
    this.listeners.set(type, listener);
  }
}

globalThis.document = {
  createElement: (tagName) => new FakeElement(tagName)
};

const { bindActionBanner, showActionBanner } = await import(
  '../src/renderer/action-banner.js'
);

test('only four notifications stay visible simultaneously', () => {
  const host = new FakeElement('div');
  bindActionBanner(host);

  for (let index = 1; index <= 6; index++) {
    showActionBanner('info', `Notification ${index}`, { timeoutMs: 0 });
  }

  assert.equal(host.children.length, 4);
  assert.deepEqual(
    host.children.map((toast) => toast.children[0].textContent),
    ['Notification 3', 'Notification 4', 'Notification 5', 'Notification 6']
  );
});
