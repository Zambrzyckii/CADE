const folder = 'pictures/';

export interface PictureSource { run: string; names: readonly string[] }

export function pictureAddress(source: PictureSource | null, address: string): string | null {
  if (source === null) {
    return null;
  }

  const name = address.startsWith(folder) ? address.slice(folder.length) : address;
  if (!source.names.includes(name)) {
    return null;
  }

  return `/api/runs/${encodeURIComponent(source.run)}/pictures/${encodeURIComponent(name)}`;
}
