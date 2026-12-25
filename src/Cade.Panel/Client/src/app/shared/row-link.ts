/** A click beside the links of a row follows its first link, which is the one that a keyboard reaches. */
export function followRowLink(click: MouseEvent): void {
  if (!(click.target as Element).closest('a')) {
    (click.currentTarget as Element).querySelector('a')?.click();
  }
}
