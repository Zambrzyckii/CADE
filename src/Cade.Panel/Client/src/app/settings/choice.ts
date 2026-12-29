import { Component, ElementRef, input, linkedSignal, output, signal, viewChild } from '@angular/core';

let made = 0;

@Component({
  selector: 'cade-choice',
  template: `
    <button
      class="field choice"
      type="button"
      role="combobox"
      aria-haspopup="listbox"
      [attr.aria-label]="label()"
      [attr.aria-controls]="id"
      [attr.aria-expanded]="open()"
      [attr.aria-activedescendant]="open() ? optionId(active()) : null"
      [disabled]="disabled()"
      (click)="open() ? close() : show()"
      (keydown)="press($event)"
      (blur)="close()">
      <span class="names">
        <span>{{ picked() }}</span>
        @for (name of names(); track name) {
          <span class="spare" aria-hidden="true">{{ name }}</span>
        }
      </span>
    </button>
    <div
      #list
      class="options"
      popover="manual"
      role="listbox"
      [id]="id"
      [attr.aria-label]="label()"
      (mousedown)="$event.preventDefault()">
      @for (name of names(); track name; let at = $index) {
        <div
          class="option"
          role="option"
          [id]="optionId(at)"
          [class.active]="at === active()"
          [attr.aria-selected]="name === picked()"
          (mousemove)="active.set(at)"
          (click)="pick(name)">
          {{ name }}
        </div>
      }
    </div>
  `,
  host: { class: 'chooser' },
})
export class Choice {
  private readonly list = viewChild.required<ElementRef<HTMLElement>>('list');

  readonly label = input.required<string>();
  readonly names = input.required<string[]>();
  readonly value = input.required<string>();
  readonly disabled = input(false);

  readonly changed = output<string>();

  protected readonly id = `choice-${++made}`;
  protected readonly picked = linkedSignal(() => this.value());
  protected readonly open = signal(false);
  protected readonly active = signal(0);

  protected optionId(at: number): string {
    return `${this.id}-${at}`;
  }

  protected show(): void {
    this.active.set(Math.max(this.names().indexOf(this.picked()), 0));
    this.list().nativeElement.showPopover();
    this.open.set(true);
  }

  protected close(): void {
    if (this.open()) {
      this.list().nativeElement.hidePopover();
      this.open.set(false);
    }
  }

  protected pick(name: string): void {
    this.close();
    if (name !== this.picked()) {
      this.picked.set(name);
      this.changed.emit(name);
    }
  }

  protected press(event: KeyboardEvent): void {
    if (event.ctrlKey || event.altKey || event.metaKey || event.key === 'Tab') {
      return;
    }

    if (this.open()) {
      this.pressOpen(event);
    } else if (event.key === 'ArrowDown' || event.key === 'ArrowUp') {
      event.preventDefault();
      this.show();
    }
  }

  private pressOpen(event: KeyboardEvent): void {
    event.preventDefault();
    if (event.key === 'Escape') {
      this.close();
    } else if (event.key === 'Enter' || event.key === ' ') {
      this.pick(this.names()[this.active()]);
    } else {
      this.active.set(movedTo(event.key, this.active(), this.names()));
    }
  }
}

function movedTo(key: string, active: number, names: string[]): number {
  const last = names.length - 1;
  switch (key) {
    case 'ArrowDown':
      return Math.min(active + 1, last);
    case 'ArrowUp':
      return Math.max(active - 1, 0);
    case 'Home':
      return 0;
    case 'End':
      return last;
    default:
      return firstWith(key, active, names);
  }
}

function firstWith(letter: string, active: number, names: string[]): number {
  const around = [...names.keys()].map(step => (active + 1 + step) % names.length);
  return around.find(at => names[at].startsWith(letter.toLowerCase())) ?? active;
}
