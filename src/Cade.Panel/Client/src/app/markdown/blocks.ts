import { NgTemplateOutlet } from '@angular/common';
import { Component, input } from '@angular/core';

import { lostPictureWords } from '../shared/document-words';
import { Diagram } from './diagram';
import { MarkdownInline } from './inline';
import type { Block } from './nodes';

@Component({
  selector: 'cade-md-blocks',
  imports: [Diagram, MarkdownInline, NgTemplateOutlet],
  template: `
    @for (block of blocks(); track $index) {
      @switch (block.kind) {
        @case ('heading') {
          @switch (block.depth) {
            @case (1) {
              <h3><cade-md-inline [parts]="block.parts" /></h3>
            }
            @case (2) {
              <h4><cade-md-inline [parts]="block.parts" /></h4>
            }
            @default {
              <h5><cade-md-inline [parts]="block.parts" /></h5>
            }
          }
        }
        @case ('paragraph') {
          <p><cade-md-inline [parts]="block.parts" /></p>
        }
        @case ('line') {
          <cade-md-inline [parts]="block.parts" />
        }
        @case ('picture') {
          <figure>
            <div class="pic"><img [src]="block.address" [alt]="block.text" /></div>
            <figcaption>{{ block.text }}</figcaption>
          </figure>
        }
        @case ('lost') {
          <p class="soft">{{ lostPictureWords }} {{ block.text }}</p>
        }
        @case ('diagram') {
          <cade-diagram [text]="block.text" />
        }
        @case ('quote') {
          <blockquote><cade-md-blocks class="contents" [blocks]="block.blocks" /></blockquote>
        }
        @case ('list') {
          @if (block.ordered) {
            <ol [start]="block.start">
              <ng-container [ngTemplateOutlet]="rows" [ngTemplateOutletContext]="{ items: block.items }" />
            </ol>
          } @else {
            <ul>
              <ng-container [ngTemplateOutlet]="rows" [ngTemplateOutletContext]="{ items: block.items }" />
            </ul>
          }
        }
        @case ('table') {
          <div class="wide">
            <table>
              <thead>
                <tr>
                  @for (cell of block.head; track $index) {
                    <th [style.text-align]="cell.align"><cade-md-inline [parts]="cell.parts" /></th>
                  }
                </tr>
              </thead>
              <tbody>
                @for (row of block.rows; track $index) {
                  <tr>
                    @for (cell of row; track $index) {
                      <td [style.text-align]="cell.align"><cade-md-inline [parts]="cell.parts" /></td>
                    }
                  </tr>
                }
              </tbody>
            </table>
          </div>
        }
        @case ('rule') {
          <hr />
        }
        @case ('raw') {
          <p class="pre">{{ block.text }}</p>
        }
        @default {
          <pre><code>{{ block.text }}</code></pre>
        }
      }
    }
    <ng-template #rows let-items="items">
      @for (item of items; track $index) {
        <li [class.todo]="item.task">
          @if (item.task) {
            <i class="tick" role="img" [class.on]="item.done" [attr.aria-label]="item.done ? 'Done' : 'Open'"></i>
            <div><cade-md-blocks class="contents" [blocks]="item.blocks" /></div>
          } @else {
            <cade-md-blocks class="contents" [blocks]="item.blocks" />
          }
        </li>
      }
    </ng-template>
  `,
})
export class MarkdownBlocks {
  readonly blocks = input.required<Block[]>();

  protected readonly lostPictureWords = lostPictureWords;
}
