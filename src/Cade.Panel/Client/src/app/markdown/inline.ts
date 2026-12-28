import { Component, input } from '@angular/core';

import { lostPictureWords } from '../shared/document-words';
import type { Inline } from './nodes';

@Component({
  selector: 'cade-md-inline',
  template: `
    @for (node of parts(); track $index) {
      @switch (node.kind) {
        @case ('strong') {
          <strong><cade-md-inline [parts]="node.parts" /></strong>
        }
        @case ('em') {
          <em><cade-md-inline [parts]="node.parts" /></em>
        }
        @case ('del') {
          <del><cade-md-inline [parts]="node.parts" /></del>
        }
        @case ('code') {
          <code>{{ node.text }}</code>
        }
        @case ('break') {
          <br />
        }
        @case ('link') {
          <a class="link" target="_blank" rel="noopener noreferrer" [href]="node.address">
            <cade-md-inline [parts]="node.parts" />
          </a>
          @if (node.text !== node.address) {
            <span class="addr" dir="ltr">{{ node.address }}</span>
          }
        }
        @case ('address') {
          <cade-md-inline [parts]="node.parts" />
          @if (node.text !== node.address) {
            <span class="addr" dir="ltr">{{ node.address }}</span>
          }
        }
        @case ('picture') {
          <img [src]="node.address" [alt]="node.text" />
        }
        @case ('lost') {
          <span class="soft">{{ lostPictureWords }} {{ node.text }}</span>
        }
        @default {
          <ng-container>{{ node.text }}</ng-container>
        }
      }
    }
  `,
  host: { class: 'contents' },
})
export class MarkdownInline {
  readonly parts = input.required<Inline[]>();

  protected readonly lostPictureWords = lostPictureWords;
}
