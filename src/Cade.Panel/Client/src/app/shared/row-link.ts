export function followRowLink(click: MouseEvent): void {
  if (!(click.target as Element).closest('a')) {
    (click.currentTarget as Element).querySelector('a')?.click();
  }
}
