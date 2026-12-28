export const lineBreaks = /\r\n|\r|\n/;
// marked ends a table only at a line of spaces, so trim() would count too little.
export const spacesOnly = /^ *$/;
