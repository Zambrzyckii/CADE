import { Component, ElementRef, input, output, viewChild } from '@angular/core';

@Component({
  selector: 'cade-amount',
  template: `
    <span class="stepper">
      <input
        #field
        class="field num stepped"
        type="number"
        [min]="step()"
        [step]="step()"
        [attr.aria-label]="label()"
        [value]="value()"
        [disabled]="disabled()"
        (input)="changed.emit(field.value)" />
      <span class="steps" aria-hidden="true" (mousedown)="$event.preventDefault()">
        <button type="button" tabindex="-1" [disabled]="disabled()" (click)="move('up')"></button>
        <button type="button" tabindex="-1" [disabled]="disabled()" (click)="move('down')"></button>
      </span>
    </span>
    @if (unit()) {
      <span class="label">{{ unit() }}</span>
    }
  `,
  host: { class: 'amount' },
})
export class Amount {
  private readonly field = viewChild.required<ElementRef<HTMLInputElement>>('field');

  readonly label = input.required<string>();
  readonly value = input.required<string>();
  readonly step = input.required<number>();
  readonly unit = input('');
  readonly disabled = input(false);

  readonly changed = output<string>();

  protected move(way: 'up' | 'down'): void {
    const field = this.field().nativeElement;
    if (way === 'up') {
      field.stepUp();
    } else {
      field.stepDown();
    }

    field.focus();
    this.changed.emit(field.value);
  }
}
