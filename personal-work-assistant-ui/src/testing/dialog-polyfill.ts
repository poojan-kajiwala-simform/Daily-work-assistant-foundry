/** jsdom lacks <dialog>.showModal(); the app's modal uses it, so specs that render modals import this. */
const proto = (globalThis as unknown as { HTMLDialogElement?: { prototype: Record<string, unknown> } }).HTMLDialogElement?.prototype;
if (proto) {
  proto['showModal'] ??= function (this: HTMLElement) { this.setAttribute('open', ''); };
  proto['close'] ??= function (this: HTMLElement) { this.removeAttribute('open'); };
}
export {};
