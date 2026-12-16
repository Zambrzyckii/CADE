'use strict';
// Decides whether a Bash tool call would run git push, by reading its command the way bash splits it into words.
// Called by /etc/claude-code/hooks/block-push.sh on every Bash tool call, as node with an empty environment.
// Input: the hook input JSON on stdin, whose tool_input.command is the command.
// Exit codes: 0 the command may run, 2 it would run git push, 1 the input or the command could not be read.
// Prints nothing on stdout.

const EXIT_ALLOW = 0;
const EXIT_UNREADABLE = 1;
const EXIT_PUSH = 2;

// The hook has no timeout of its own, and a hook that runs too long may let the call through, so every
// unbounded part of the work has a cap, and passing one blocks the command.
// The deepest the reader goes into quotes inside quotes, $( ), backquotes and nested braces. A bash -c inside
// an eval inside a double quoted argument is three, and no ordinary command gets near twelve.
const MAX_NESTING = 12;
// The most words one word may expand to through braces. {1..1000} is a thousand.
const MAX_BRACE_WORDS = 100000;
// The most work the reader may do, counted in characters scanned or built by brace expansion, plus SETUP_COST for
// every scan and every word. The slowest input measured spends it in under a second, and a heredoc of about
// 850 KB of C#, far more than one tool call writes, stays under it.
const MAX_WORK = 32000000;
// Setting up one scan or one word costs about as much as scanning this many characters.
const SETUP_COST = 32;
// A glob counts as a name of git only with at least two plain characters, so that ls * and ls *h stay allowed.
const MIN_GLOB_LITERALS = 2;

// The global options of git 2.56 that take their operand as the next word, and those that take none.
// An option on neither list is read both ways, see subcommandPositions.
const GIT_OPTIONS_WITH_OPERAND = new Set([
  '-C', '-c', '--git-dir', '--work-tree', '--namespace', '--config-env', '--attr-source', '--shallow-file',
]);
const GIT_OPTIONS_WITHOUT_OPERAND = new Set([
  '-v', '--version', '-h', '--help', '-p', '--paginate', '-P', '--no-pager', '--bare', '--no-replace-objects',
  '--no-lazy-fetch', '--no-optional-locks', '--no-advice', '--literal-pathspecs', '--no-literal-pathspecs',
  '--glob-pathspecs', '--noglob-pathspecs', '--icase-pathspecs', '--exec-path', '--html-path', '--man-path',
  '--info-path',
]);
// push and its plumbing push. subtree and lfs push when push follows them.
const PUSH_SUBCOMMANDS = new Set(['push', 'send-pack', 'http-push']);
const PUSH_FAMILIES = new Set(['subtree', 'lfs']);
// The program names a glob in the git word is matched against.
const GIT_NAMES = ['git', ...[...PUSH_SUBCOMMANDS, ...PUSH_FAMILIES].map(name => `git-${name}`)];

// How a text is read. TOP is the command itself. SCRIPT is text a shell may run again, such as the argument of
// bash -c. LINE is one line of a heredoc body. DATA is a heredoc body that bash expands, as cat <<EOF does.
const TOP = 'top';
const SCRIPT = 'script';
const LINE = 'line';
const DATA = 'data';

// Every character of a word is unquoted, quoted, or part of an expansion that only happens at run time.
const UNQUOTED = 'u';
const QUOTED = 'q';
const EXPANSION = 'x';
// The closing } of a ${...} whose operand reads as git, such as ${x:-git}. The rest of it is EXPANSION.
const GIT_EXPANSION = 'g';

const WORD_ENDS = new Set([' ', '\t', '\n', ';', '&', '|', '<', '>', '(', ')']);
// Characters that start an escape, a quoted string or an expansion inside a word.
const PART_STARTS = new Set(['\\', '\'', '"', '$', '`']);
const PARENTHESES = new Set(['(', ')']);
const WILDCARDS = new Set(['*', '?', '[']);
const OPERATOR_STARTS = new Set([';', '&', '|', '<', '>']);
const OPERATORS = [
  '<<<', '<<-', ';;&', '&>>', '<<', '>>', '<>', '<&', '>&', '>|', '&>', '&&', '||', '|&', ';;', ';&', '<', '>', '&',
  '|', ';',
];
const REDIRECTIONS = new Set(['<<<', '<<-', '&>>', '<<', '>>', '<>', '<&', '>&', '>|', '&>', '<', '>']);
const HEREDOC_OPERATORS = new Set(['<<', '<<-']);
const DOUBLE_QUOTE_ESCAPES = new Set(['$', '`', '"', '\\']);
const HEREDOC_ESCAPES = new Set(['$', '`', '\\']);
const BACKQUOTE_ESCAPES = new Set(['$', '`', '\\']);
// Unquoted, these make the shell change a word. A ( only gets into a word through an extglob group.
const CHANGING_CHARACTERS = new Set(['*', '?', '[', '{', '(']);
const EXTGLOB_OPERATORS = new Set(['@', '!', '?', '*', '+']);
// The name and the operator that open ${...}, such as x:- or #x or a[1]//, before its operand. The parts match
// mostly distinct characters, so the pattern stays linear on any text.
const PARAMETER_HEAD = /^[!#]?(?:[A-Za-z_][A-Za-z0-9_]*|[0-9]+|[@*#?$!-])?(?:\[[^\]]*\])?[-:=?+#%/^,@]*/;
const SPLITTING_CHARACTERS = new Set([' ', '\t', '\n', '{', '$', '`']);
const REREAD_CHARACTERS = new Set([...SPLITTING_CHARACTERS, '\'', '"', '\\']);
const ANSI_C_ESCAPES = new Map([
  ['a', '\x07'], ['b', '\b'], ['e', '\x1b'], ['E', '\x1b'], ['f', '\f'], ['n', '\n'], ['r', '\r'], ['t', '\t'],
  ['v', '\v'], ['\\', '\\'], ['\'', '\''], ['"', '"'], ['?', '?'],
]);
const ANSI_C_NUMBERS = new Map([
  ['x', { base: 16, digits: 2 }], ['u', { base: 16, digits: 4 }], ['U', { base: 16, digits: 8 }],
]);

class Unreadable extends Error {}

let work = 0;

function spend(characters) {
  work += characters;
  if (work > MAX_WORK) {
    throw new Unreadable('too much work');
  }
}

// Words

function newWord() {
  return { value: '', mask: '', quoted: false, lastCharacter: '', lastKind: '' };
}

// Also records the last character and its kind, because reading the end of a long word that is still being built
// makes V8 copy the whole string.
function append(word, text, kind) {
  if (text.length > 0) {
    word.value += text;
    word.mask += kind.repeat(text.length);
    word.lastCharacter = text[text.length - 1];
    word.lastKind = kind;
  }
}

function sliceWord(word, start, end = word.value.length) {
  return { value: word.value.slice(start, end), mask: word.mask.slice(start, end), quoted: word.quoted };
}

function lastSegment(word) {
  return sliceWord(word, word.value.lastIndexOf('/') + 1);
}

// A word the shell still changes at run time, through an expansion or an unquoted glob, brace or extglob group,
// could turn into push, so as a subcommand it counts as one.
function shellWouldChange(word) {
  for (let i = 0; i < word.value.length; i++) {
    if (word.mask[i] === EXPANSION) {
      return true;
    }
    if (word.mask[i] === UNQUOTED && CHANGING_CHARACTERS.has(word.value[i])) {
      return true;
    }
  }
  return false;
}

function holdsAny(text, characters) {
  for (const character of text) {
    if (characters.has(character)) {
      return true;
    }
  }
  return false;
}

// Tokenizer: one pass over the text with a quote state, because a quoted newline is part of a word.

function tokenize(text, mode, depth) {
  const lexer = {
    text, pos: 0, mode, nesting: depth, commands: [], substitutions: [], bodies: [], heredocs: [], unbalanced: false,
  };
  if (mode === DATA) {
    readDoubleQuoted(lexer, newWord(), true);
  } else {
    readList(lexer, false);
  }
  return lexer;
}

// Reads simple commands up to the end of the text, or up to the ) that closes a $( substitution.
// A command is a list of words and redirection operators.
function readList(lexer, inSubstitution) {
  const { text } = lexer;
  let command = [];
  let parentheses = 0;
  let tagOperator = null;
  const endCommand = () => {
    if (command.length > 0) {
      lexer.commands.push(command);
    }
    command = [];
    tagOperator = null;
  };
  while (lexer.pos < text.length) {
    const character = text[lexer.pos];
    if (character === ' ' || character === '\t') {
      lexer.pos++;
    } else if (character === '\\' && text[lexer.pos + 1] === '\n') {
      lexer.pos += 2;
    } else if (character === '\n') {
      lexer.pos++;
      endCommand();
      readHeredocBodies(lexer, inSubstitution);
    } else if (character === '#' && lexer.mode !== LINE) {
      // Quotes and backslashes in a comment are plain text, so they cannot open a quote that hides the next line.
      const newline = text.indexOf('\n', lexer.pos);
      lexer.pos = newline < 0 ? text.length : newline;
    } else if (character === '(') {
      lexer.pos++;
      parentheses++;
      endCommand();
    } else if (character === ')') {
      lexer.pos++;
      endCommand();
      if (parentheses > 0) {
        parentheses--;
      } else if (inSubstitution) {
        return;
      }
    } else if (OPERATOR_STARTS.has(character) && !startsProcessSubstitution(text, lexer.pos)) {
      const operator = OPERATORS.find(candidate => text.startsWith(candidate, lexer.pos));
      lexer.pos += operator.length;
      if (REDIRECTIONS.has(operator)) {
        command.push({ operator });
        tagOperator = HEREDOC_OPERATORS.has(operator) ? operator : null;
      } else {
        endCommand();
      }
    } else {
      const word = readWord(lexer);
      if (isDescriptorPrefix(word, text[lexer.pos])) {
        continue;
      }
      if (tagOperator !== null) {
        lexer.heredocs.push({ tag: word.value, stripTabs: tagOperator === '<<-', quoted: word.quoted });
        tagOperator = null;
      }
      command.push(word);
    }
  }
  endCommand();
  if (inSubstitution) {
    lexer.unbalanced = true;
  }
}

// The 2 of 2>/dev/null and the {fd} of {fd}>file name a file descriptor, not an argument, so git 2>x push stays a push.
function isDescriptorPrefix(word, next) {
  if (next !== '<' && next !== '>') {
    return false;
  }
  const unquoted = !word.mask.includes(QUOTED) && !word.mask.includes(EXPANSION);
  return unquoted && /^(?:[0-9]+|\{[A-Za-z_][A-Za-z0-9_]*\})$/.test(word.value);
}

// Reads one word, keeping for every character whether it was unquoted, quoted or an expansion.
function readWord(lexer) {
  const { text } = lexer;
  const word = newWord();
  while (lexer.pos < text.length) {
    if (startsProcessSubstitution(text, lexer.pos)) {
      readSubstitution(lexer, word);
    } else if (startsExtglob(text, lexer.pos, word)) {
      readExtglob(lexer, word);
    } else if (WORD_ENDS.has(text[lexer.pos])) {
      break;
    } else {
      readWordPart(lexer, word, WORD_ENDS);
    }
  }
  return word;
}

// Reads one escape, quoted string or expansion of a word, or a run of plain characters up to one in stops.
function readWordPart(lexer, word, stops) {
  const { text } = lexer;
  const character = text[lexer.pos];
  const next = text[lexer.pos + 1];
  if (character === '\\') {
    // Outside quotes a backslash yields the next character, so pu\sh is push, and with a newline it joins lines.
    lexer.pos += 2;
    if (next !== '\n' && next !== undefined) {
      word.quoted = true;
      append(word, next, QUOTED);
    }
  } else if (character === '\'') {
    readSingleQuoted(lexer, word);
  } else if (character === '"') {
    lexer.pos++;
    readDoubleQuoted(lexer, word, false);
  } else if (character === '$' && next === '\'') {
    readAnsiC(lexer, word);
  } else if (character === '$' && next === '"') {
    // $"..." reads like "...", and its translation only happens at run time.
    lexer.pos += 2;
    readDoubleQuoted(lexer, word, false, EXPANSION);
  } else if (character === '`') {
    readBackquoted(lexer, word, false);
  } else if (character === '$') {
    readDollar(lexer, word);
  } else {
    let end = lexer.pos + 1;
    while (end < text.length && !stops.has(text[end]) && !PART_STARTS.has(text[end])) {
      end++;
    }
    append(word, text.slice(lexer.pos, end), UNQUOTED);
    lexer.pos = end;
  }
}

function readSingleQuoted(lexer, word) {
  let close = lexer.text.indexOf('\'', lexer.pos + 1);
  if (close < 0) {
    lexer.unbalanced = true;
    close = lexer.text.length;
  }
  append(word, lexer.text.slice(lexer.pos + 1, close), QUOTED);
  word.quoted = true;
  lexer.pos = close + 1;
}

// Reads the inside of "..." up to its closing quote. A backslash escapes only $, `, ", \ and newline there.
// A heredoc body that bash expands reads the same way, except that " is plain text and nothing closes it.
function readDoubleQuoted(lexer, word, inHeredoc, kind = QUOTED) {
  const { text } = lexer;
  const escapes = inHeredoc ? HEREDOC_ESCAPES : DOUBLE_QUOTE_ESCAPES;
  word.quoted = true;
  while (lexer.pos < text.length) {
    const character = text[lexer.pos];
    const next = text[lexer.pos + 1];
    if (character === '"' && !inHeredoc) {
      lexer.pos++;
      return;
    }
    if (character === '\\' && next === '\n') {
      lexer.pos += 2;
    } else if (character === '\\' && escapes.has(next)) {
      append(word, next, kind);
      lexer.pos += 2;
    } else if (character === '`') {
      readBackquoted(lexer, word, true);
    } else if (character === '$') {
      readDollar(lexer, word);
    } else {
      append(word, character, kind);
      lexer.pos++;
    }
  }
  if (!inHeredoc) {
    lexer.unbalanced = true;
  }
}

// $'...' decodes the ANSI-C escapes, so $'pu\x73h' is push. An escape that yields NUL ends the string, as in bash.
function readAnsiC(lexer, word) {
  const { text } = lexer;
  let pos = lexer.pos + 2;
  let decoded = '';
  let cutAtNul = false;
  while (pos < text.length && text[pos] !== '\'') {
    let character = text[pos];
    pos++;
    if (character === '\\' && pos < text.length) {
      [character, pos] = decodeEscape(text, pos);
    }
    cutAtNul = cutAtNul || character === '\0';
    if (!cutAtNul) {
      decoded += character;
    }
  }
  if (pos >= text.length) {
    lexer.unbalanced = true;
  }
  append(word, decoded, QUOTED);
  word.quoted = true;
  lexer.pos = pos + 1;
}

// Decodes the escape whose letter is at pos, and returns the text it yields and the position after it.
function decodeEscape(text, pos) {
  const letter = text[pos];
  if (ANSI_C_ESCAPES.has(letter)) {
    return [ANSI_C_ESCAPES.get(letter), pos + 1];
  }
  if (letter === 'c' && pos + 1 < text.length) {
    const control = text[pos + 1] === '?' ? 0x7f : text[pos + 1].toUpperCase().charCodeAt(0) & 0x1f;
    return [String.fromCharCode(control), pos + 2];
  }
  const octal = letter >= '0' && letter <= '7';
  const number = octal ? { base: 8, digits: 3 } : ANSI_C_NUMBERS.get(letter);
  if (number === undefined) {
    return [`\\${letter}`, pos + 1];
  }
  const start = octal ? pos : pos + 1;
  let end = start;
  while (end < start + number.digits && end < text.length && isDigitIn(text[end], number.base)) {
    end++;
  }
  if (end === start) {
    return [`\\${letter}`, pos + 1];
  }
  const code = parseInt(text.slice(start, end), number.base);
  return [code <= 0x10ffff ? String.fromCodePoint(code) : '\ufffd', end];
}

function isDigitIn(character, base) {
  return !Number.isNaN(parseInt(character, base));
}

// Reads `...`. Its inside is command text that is scanned on its own.
function readBackquoted(lexer, word, inDoubleQuotes) {
  const { text } = lexer;
  const start = lexer.pos;
  let pos = start + 1;
  let inside = '';
  while (pos < text.length && text[pos] !== '`') {
    const next = text[pos + 1];
    if (text[pos] === '\\' && (BACKQUOTE_ESCAPES.has(next) || (inDoubleQuotes && next === '"'))) {
      inside += next;
      pos += 2;
    } else {
      inside += text[pos];
      pos++;
    }
  }
  if (pos >= text.length) {
    lexer.unbalanced = true;
  }
  lexer.pos = Math.min(pos + 1, text.length);
  lexer.substitutions.push(inside);
  append(word, text.slice(start, lexer.pos), EXPANSION);
}

// Reads $name, ${...} or $( ), whose value is only known at run time.
function readDollar(lexer, word) {
  const next = lexer.text[lexer.pos + 1];
  if (next === '(') {
    readSubstitution(lexer, word);
  } else if (next === '{') {
    readParameter(lexer, word);
  } else {
    append(word, '$', EXPANSION);
    lexer.pos++;
  }
}

// Reads ${...} as one expansion, up to the brace that matches it. A } in quotes or in $( ) does not close it.
// Its operand, such as the git "push" of ${x:-git "push"}, can become words of the command, so its commands join
// this text's, as those of $( ) do. When its last word reads as git, the closing } is marked GIT_EXPANSION.
function readParameter(lexer, word) {
  const { text } = lexer;
  const start = lexer.pos;
  const nested = newWord();
  let depth = 1;
  lexer.pos += 2;
  while (lexer.pos < text.length) {
    const character = text[lexer.pos];
    const next = text[lexer.pos + 1];
    if (character === '}' && depth === 1) {
      break;
    }
    if (character === '}') {
      depth--;
      lexer.pos++;
    } else if (character === '$' && next === '{') {
      depth++;
      lexer.pos += 2;
      if (lexer.nesting + depth > MAX_NESTING) {
        throw new Unreadable('nested too deep');
      }
    } else if (character === '$' && next === '(') {
      readSubstitution(lexer, nested);
    } else if (character === '\\') {
      lexer.pos += 2;
    } else if (character === '\'') {
      readSingleQuoted(lexer, nested);
    } else if (character === '"') {
      lexer.pos++;
      readDoubleQuoted(lexer, nested, false);
    } else if (character === '`') {
      readBackquoted(lexer, nested, false);
    } else {
      lexer.pos++;
    }
  }
  if (lexer.pos >= text.length) {
    lexer.unbalanced = true;
  }
  const body = text.slice(start + 2, Math.min(lexer.pos, text.length));
  lexer.pos = Math.min(lexer.pos + 1, text.length);
  const operandText = body.slice(PARAMETER_HEAD.exec(body)[0].length);
  spend(operandText.length + SETUP_COST);
  const operand = tokenize(operandText, SCRIPT, lexer.nesting + 1);
  for (const key of ['commands', 'substitutions', 'bodies']) {
    for (const item of operand[key]) {
      lexer[key].push(item);
    }
  }
  const last = operand.commands.at(-1)?.filter(part => part.operator === undefined).at(-1);
  const namesGit = last !== undefined && gitReadings({ ...last, changes: shellWouldChange(last) }).includes(FOLLOWING);
  const expansion = text.slice(start, lexer.pos);
  append(word, expansion.slice(0, -1), EXPANSION);
  append(word, expansion.slice(-1), namesGit ? GIT_EXPANSION : EXPANSION);
}

// An extglob group such as @(push) or !(cmd) is part of its word, so the command does not split at its (.
function startsExtglob(text, pos, word) {
  return text[pos] === '(' && word.lastKind === UNQUOTED && EXTGLOB_OPERATORS.has(word.lastCharacter);
}

// Reads an extglob group up to its matching unquoted ). Quotes, escapes and expansions inside it read as in a word,
// so @("git") is the pattern git. Without extglob, bash runs !(cmd) as a subshell, so that inside is read again as
// commands. The other groups are a syntax error without extglob and a pattern with it.
function readExtglob(lexer, word) {
  const { text } = lexer;
  const start = lexer.pos;
  const operator = word.lastCharacter;
  let depth = 0;
  do {
    const character = text[lexer.pos];
    if (character === '(' || character === ')') {
      depth += character === '(' ? 1 : -1;
      if (lexer.nesting + depth > MAX_NESTING) {
        throw new Unreadable('nested too deep');
      }
      append(word, character, UNQUOTED);
      lexer.pos++;
    } else {
      readWordPart(lexer, word, PARENTHESES);
    }
  } while (depth > 0 && lexer.pos < text.length);
  if (depth > 0) {
    lexer.unbalanced = true;
  }
  if (operator === '!') {
    lexer.substitutions.push(text.slice(start + 1, depth === 0 ? lexer.pos - 1 : lexer.pos));
  }
}

// <( ) and >( ) are part of a word as $( ) is, so git --namespace <(true) push keeps push in its command.
function startsProcessSubstitution(text, pos) {
  return (text[pos] === '<' || text[pos] === '>') && text[pos + 1] === '(';
}

// Reads $( ), <( ) or >( ). The commands inside are read in place, and the word holds an expansion.
function readSubstitution(lexer, word) {
  const start = lexer.pos;
  lexer.pos += 2;
  lexer.nesting++;
  if (lexer.nesting > MAX_NESTING) {
    throw new Unreadable('nested too deep');
  }
  readList(lexer, true);
  lexer.nesting--;
  append(word, lexer.text.slice(start, lexer.pos), EXPANSION);
}

// An unquoted newline starts the bodies of the heredocs opened on its line, in order.
// A body ends at the first line equal to its tag, and an unterminated body runs to the end of the text.
// Inside $( ) bash also ends it at a line that starts with the tag, such as EOF), and reads the rest of that line.
function readHeredocBodies(lexer, inSubstitution) {
  const { text } = lexer;
  for (const heredoc of lexer.heredocs) {
    const start = lexer.pos;
    let end = text.length;
    while (lexer.pos < text.length) {
      const newline = text.indexOf('\n', lexer.pos);
      const lineEnd = newline < 0 ? text.length : newline;
      const line = text.slice(lexer.pos, lineEnd);
      const unindented = heredoc.stripTabs ? line.replace(/^\t+/, '') : line;
      if (unindented === heredoc.tag) {
        end = lexer.pos;
        lexer.pos = Math.min(lineEnd + 1, text.length);
        break;
      }
      if (inSubstitution && heredoc.tag !== '' && unindented.startsWith(heredoc.tag)) {
        end = lexer.pos;
        lexer.pos = lineEnd - unindented.length + heredoc.tag.length;
        break;
      }
      lexer.pos = lineEnd + 1;
    }
    lexer.pos = Math.min(lexer.pos, text.length);
    lexer.bodies.push({ text: text.slice(start, end), quoted: heredoc.quoted });
  }
  lexer.heredocs = [];
}

// Brace expansion

// Expands the unquoted braces of a word as bash does, comma lists and sequences, nested ones included.
function expandBraces(word, depth = 0) {
  if (depth > MAX_NESTING) {
    throw new Unreadable('braces nested too deep');
  }
  const group = firstBraceGroup(word);
  if (group === null) {
    return [word];
  }
  const before = sliceWord(word, 0, group.open);
  const afters = expandBraces(sliceWord(word, group.close + 1), depth + 1);
  const results = [];
  for (const choice of braceChoices(word, group)) {
    for (const middle of expandBraces(choice, depth + 1)) {
      for (const after of afters) {
        results.push(joinWords([before, middle, after], word.quoted));
        if (results.length > MAX_BRACE_WORDS) {
          throw new Unreadable('too many brace words');
        }
      }
    }
  }
  return results;
}

// Finds the leftmost unquoted {...} that holds a comma or a sequence. ${ opens no expansion.
function firstBraceGroup(word) {
  const { value, mask } = word;
  const opens = [];
  const holdsComma = [];
  let first = null;
  for (let i = 0; i < value.length; i++) {
    if (mask[i] !== UNQUOTED) {
      continue;
    }
    if (value[i] === '{') {
      opens.push(i);
      holdsComma.push(false);
    } else if (value[i] === ',' && opens.length > 0) {
      holdsComma[holdsComma.length - 1] = true;
    } else if (value[i] === '}' && opens.length > 0) {
      const open = opens.pop();
      const comma = holdsComma.pop();
      const parameter = open > 0 && value[open - 1] === '$' && mask[open - 1] === EXPANSION;
      if (parameter || (first !== null && first.open < open)) {
        continue;
      }
      const sequence = comma ? null : sequenceOf(word, open, i);
      if (comma || sequence !== null) {
        first = { open, close: i, sequence };
      }
    }
  }
  return first;
}

// The words of a sequence, or the parts of a comma list split at its own commas, not at those of nested braces.
function braceChoices(word, group) {
  if (group.sequence !== null) {
    return group.sequence.map(value => ({ value, mask: UNQUOTED.repeat(value.length), quoted: word.quoted }));
  }
  const choices = [];
  let start = group.open + 1;
  let nested = 0;
  for (let i = start; i < group.close; i++) {
    if (word.mask[i] !== UNQUOTED) {
      continue;
    }
    if (word.value[i] === '{') {
      nested++;
    } else if (word.value[i] === '}') {
      nested--;
    } else if (word.value[i] === ',' && nested === 0) {
      choices.push(sliceWord(word, start, i));
      start = i + 1;
    }
  }
  choices.push(sliceWord(word, start, group.close));
  return choices;
}

// Reads {x..y} and {x..y..step}, where x and y are both integers or both single letters, into its words.
function sequenceOf(word, open, close) {
  const inside = sliceWord(word, open + 1, close);
  // A sequence expression is short, which keeps this check constant time for every brace of a long word.
  if (inside.value.length > 64 || inside.mask.includes(QUOTED) || inside.mask.includes(EXPANSION)) {
    return null;
  }
  const parts = inside.value.split('..');
  if (parts.length < 2 || parts.length > 3 || (parts.length === 3 && !/^-?[0-9]+$/.test(parts[2]))) {
    return null;
  }
  const step = Math.abs(parts.length === 3 ? Number(parts[2]) : 1) || 1;
  if (parts.every((part, i) => i === 2 || /^-?[0-9]+$/.test(part))) {
    return sequenceWords(Number(parts[0]), Number(parts[1]), step, String);
  }
  if (/^[A-Za-z]$/.test(parts[0]) && /^[A-Za-z]$/.test(parts[1])) {
    return sequenceWords(parts[0].charCodeAt(0), parts[1].charCodeAt(0), step, code => String.fromCharCode(code));
  }
  return null;
}

function sequenceWords(start, end, step, spell) {
  const count = Math.floor(Math.abs(end - start) / step) + 1;
  if (!Number.isSafeInteger(start) || !Number.isSafeInteger(end) || count > MAX_BRACE_WORDS) {
    throw new Unreadable('brace sequence too long');
  }
  const direction = start <= end ? step : -step;
  return Array.from({ length: count }, (_, i) => spell(start + i * direction));
}

function joinWords(words, quoted) {
  const joined = { value: words.map(word => word.value).join(''), mask: words.map(word => word.mask).join(''), quoted };
  spend(joined.value.length);
  return joined;
}

// The arguments a word becomes. Bash drops an unquoted word that expands to nothing, as {push,} leaves.
function argumentsOf(word) {
  const changes = shellWouldChange(word);
  const words = expandBraces(word).filter(argument => argument.value !== '' || argument.quoted);
  spend(words.length * SETUP_COST);
  return words.map(argument => ({ ...argument, changes }));
}

// Detection

const FOLLOWING = { following: true };
const PUSHES = { pushes: true };

// A word whose last path segment is git counts as git, and git-<name> as git followed by <name>, because git
// dispatches its builtins by argv[0]. The other readings fail closed on what the shell may still make of the word.
function gitReadings(word) {
  const readings = [];
  // Every reading needs the text git or a glob, and a glob makes the word one the shell would change.
  if (!word.changes && !word.value.includes('git')) {
    return readings;
  }
  const segment = lastSegment(word);
  for (const name of possibleNames(segment)) {
    if (name.value === 'git') {
      readings.push(FOLLOWING);
    } else if (name.value.startsWith('git-')) {
      readings.push(nameReading(sliceWord(name, 4)));
    }
    if (word.changes) {
      readings.push(...globReadings(name));
    }
  }
  // git glued to an expansion, such as git$IFS, may be split into git and push.
  const expansion = word.mask.indexOf(EXPANSION);
  if (expansion > 0 && lastSegment(sliceWord(word, 0, expansion)).value === 'git') {
    readings.push(PUSHES);
  }
  // A ${...} whose operand reads as git may leave git when it ends the name, as ${x:-"g"it} does, or git-<name>
  // when a - follows it, as in ${x:-git}-push.
  const marked = segment.mask.lastIndexOf(GIT_EXPANSION);
  if (marked >= 0 && marked === segment.value.length - 1) {
    readings.push(FOLLOWING);
  } else if (marked >= 0 && segment.value[marked + 1] === '-') {
    readings.push(nameReading(sliceWord(segment, marked + 2)));
  }
  return readings;
}

// The names a last segment may stand for. As written, with its expansions empty, as ${x}git is, and with its
// extglob groups replaced, as /usr/bin/@(git) is.
function possibleNames(segment) {
  const names = [segment];
  if (segment.mask.includes(EXPANSION)) {
    spend(segment.value.length + SETUP_COST);
    const withoutExpansions = sliceWord(segment, 0, 0);
    for (let i = 0; i < segment.value.length; i++) {
      if (segment.mask[i] !== EXPANSION && segment.mask[i] !== GIT_EXPANSION) {
        append(withoutExpansions, segment.value[i], segment.mask[i]);
      }
    }
    names.push(withoutExpansions);
  }
  return names.concat(extglobNames(segment));
}

// The names an extglob segment may stand for. Each group is replaced by each of its alternatives, and by nothing for
// ?( and *(, until no group is left, so /usr/bin/g@(i)@(t) and /usr/bin/git?(x) both give /usr/bin/git. A group that
// has to repeat to name git, such as *(g|i|t), and !(...) are not followed.
function extglobNames(segment) {
  const names = [];
  const pending = [segment];
  while (pending.length > 0) {
    const name = pending.pop();
    const group = firstExtglobGroup(name);
    if (group === null) {
      if (name !== segment) {
        names.push(name);
      }
      continue;
    }
    const before = sliceWord(name, 0, group.open - 1);
    const after = sliceWord(name, group.close);
    const choices = group.alternatives.map(({ start, end }) => sliceWord(name, start, end));
    if (group.optional) {
      choices.push(sliceWord(name, 0, 0));
    }
    for (const choice of choices) {
      pending.push(joinWords([before, choice, after], name.quoted));
    }
    if (names.length + pending.length > MAX_BRACE_WORDS) {
      throw new Unreadable('too many extglob names');
    }
  }
  return names;
}

// Finds the first extglob group of a word other than !(...), with the start and end of each alternative and the
// index just past its ).
function firstExtglobGroup(word) {
  const { value, mask } = word;
  spend(value.length + SETUP_COST);
  for (let open = value.indexOf('('); open >= 0; open = value.indexOf('(', open + 1)) {
    if (open < 1 || mask[open] !== UNQUOTED || mask[open - 1] !== UNQUOTED || !EXTGLOB_OPERATORS.has(value[open - 1])) {
      continue;
    }
    const alternatives = [];
    let start = open + 1;
    let depth = 1;
    let close = start;
    for (; close < value.length && depth > 0; close++) {
      if (mask[close] !== UNQUOTED) {
        continue;
      }
      depth += value[close] === '(' ? 1 : value[close] === ')' ? -1 : 0;
      if ((value[close] === '|' && depth === 1) || depth === 0) {
        alternatives.push({ start, end: close });
        start = close + 1;
      }
    }
    if (depth > 0) {
      return null;
    }
    if (value[open - 1] !== '!') {
      return { open, close, alternatives, optional: value[open - 1] === '?' || value[open - 1] === '*' };
    }
    open = close - 1;
  }
  return null;
}

function holdsWildcard(word) {
  for (let i = 0; i < word.value.length; i++) {
    if (word.mask[i] === UNQUOTED && WILDCARDS.has(word.value[i])) {
      return true;
    }
  }
  return false;
}

// A glob with at least MIN_GLOB_LITERALS plain characters that could name git or a git-<name> program that pushes.
function globReadings(name) {
  if (!holdsWildcard(name)) {
    return [];
  }
  spend(name.value.length + SETUP_COST);
  const glob = globTokens(name);
  if (!glob.some(token => token.wildcard) || glob.filter(token => !token.wildcard).length < MIN_GLOB_LITERALS) {
    return [];
  }
  return GIT_NAMES
    .filter(candidate => globMatches(glob, candidate))
    .map(match => (match === 'git' ? FOLLOWING : PUSHES));
}

function nameReading(name) {
  return { subcommand: { ...name, changes: shellWouldChange(name) } };
}

// Splits the unquoted glob characters of a segment from its plain ones. A bracket expression counts as any one
// character, which can only make more globs match. A run of * is one token, because it matches what one * does.
function globTokens(segment) {
  const { value, mask } = segment;
  const closes = new Array(value.length + 1).fill(-1);
  for (let i = value.length - 1; i >= 0; i--) {
    closes[i] = mask[i] === UNQUOTED && value[i] === ']' ? i : closes[i + 1];
  }
  const tokens = [];
  for (let i = 0; i < value.length; i++) {
    const unquoted = mask[i] === UNQUOTED;
    let close = -1;
    if (unquoted && value[i] === '[') {
      const first = value[i + 1] === '!' || value[i + 1] === '^' ? i + 2 : i + 1;
      close = first < value.length ? closes[value[first] === ']' ? first + 1 : first] : -1;
    }
    if (unquoted && value[i] === '*') {
      if (tokens.at(-1)?.wildcard !== 'any run') {
        tokens.push({ wildcard: 'any run' });
      }
    } else if ((unquoted && value[i] === '?') || close > i) {
      tokens.push({ wildcard: 'one' });
      i = Math.max(i, close);
    } else {
      tokens.push({ character: value[i] });
    }
  }
  return tokens;
}

// Matches glob tokens against a short name, keeping the set of positions in the name that the tokens can reach.
// This is linear in the tokens, where a regular expression built from the glob could backtrack. A glob with more
// one-character tokens than the name has characters cannot match, which bounds the loop by the name's length.
function globMatches(tokens, name) {
  if (tokens.filter(token => token.wildcard !== 'any run').length > name.length) {
    return false;
  }
  let reachable = new Set([0]);
  for (const token of tokens) {
    const next = new Set();
    if (token.wildcard === 'any run') {
      for (let pos = Math.min(...reachable); pos <= name.length; pos++) {
        next.add(pos);
      }
    } else {
      for (const pos of reachable) {
        if (pos < name.length && (token.wildcard === 'one' || token.character === name[pos])) {
          next.add(pos + 1);
        }
      }
    }
    if (next.size === 0) {
      return false;
    }
    reachable = next;
  }
  return reachable.has(name.length);
}

// Finds every word that git could take as its subcommand. An unknown option is read both as taking
// one operand word and as taking none, so a push hidden behind it is still found. Walking a set of positions
// keeps this linear where trying every combination would double with each unknown option.
function subcommandPositions(words, start) {
  const positions = [];
  const seen = new Set();
  const pending = [start];
  while (pending.length > 0) {
    const pos = pending.pop();
    if (pos >= words.length || seen.has(pos)) {
      continue;
    }
    seen.add(pos);
    const { value } = words[pos];
    if (!value.startsWith('-')) {
      positions.push(pos);
    } else if (GIT_OPTIONS_WITH_OPERAND.has(value)) {
      pending.push(pos + 2);
    } else if (GIT_OPTIONS_WITHOUT_OPERAND.has(value) || value.includes('=')) {
      pending.push(pos + 1);
    } else {
      pending.push(pos + 1, pos + 2);
    }
  }
  return positions;
}

function subcommandPushes(subcommand, context, next) {
  if (subcommand.changes || PUSH_SUBCOMMANDS.has(subcommand.value)) {
    return true;
  }
  if (!PUSH_FAMILIES.has(subcommand.value)) {
    return false;
  }
  return context.lastPush >= next || (next < context.words.length && context.words[next].changes);
}

function readingPushes(reading, context, next) {
  if (reading.pushes) {
    return true;
  }
  if (reading.subcommand) {
    return subcommandPushes(reading.subcommand, context, next);
  }
  return subcommandPositions(context.words, next).some(pos => subcommandPushes(context.words[pos], context, pos + 1));
}

// Every word is checked, not only the first, so an assignment, env, sudo or xargs before git hides nothing.
function findsPush(words) {
  const context = { words, lastPush: words.map(word => word.value).lastIndexOf('push') };
  return words.some((word, index) => gitReadings(word).some(reading => readingPushes(reading, context, index + 1)));
}

// Text the shell may read again as commands. A quoted word may be the argument of bash -c. eval joins the words
// after it. A pipe into sh reads back the words a command prints, so the whole command is joined too.
function rescanTexts(argv, targets) {
  const texts = [];
  for (const word of [...argv, ...targets]) {
    if (word.quoted && holdsAny(word.value, SPLITTING_CHARACTERS)) {
      texts.push(word.value);
    }
  }
  const evalAt = argv.findIndex(word => word.value === 'eval');
  if (evalAt >= 0) {
    texts.push(argv.slice(evalAt + 1).map(word => word.value).join(' '));
  }
  if (argv.some(word => word.quoted && holdsAny(word.value, REREAD_CHARACTERS))) {
    texts.push(argv.map(word => word.value).join(' '));
  }
  return texts;
}

function commandPushes(command, depth) {
  const argv = [];
  const targets = [];
  for (let i = 0; i < command.length; i++) {
    if (command[i].operator === undefined) {
      for (const argument of argumentsOf(command[i])) {
        argv.push(argument);
      }
    } else if (i + 1 < command.length && command[i + 1].operator === undefined) {
      i++;
      targets.push(command[i]);
    }
  }
  return findsPush(argv) || rescanTexts(argv, targets).some(text => scanText(text, depth + 1, SCRIPT));
}

// The lines of a body, joined where a backslash ends one, because bash joins them in a body too.
function bodyLines(text) {
  const lines = [];
  let joined = '';
  for (const line of text.split('\n')) {
    let backslashes = 0;
    while (backslashes < line.length && line[line.length - 1 - backslashes] === '\\') {
      backslashes++;
    }
    if (backslashes % 2 === 1) {
      joined += line.slice(0, -1);
    } else {
      lines.push(joined + line);
      joined = '';
    }
  }
  if (joined !== '') {
    lines.push(joined);
  }
  return lines;
}

// A heredoc body flags when any of three readings does. Line by line, where an unbalanced quote ends with its
// line and fails nothing, so prose such as don't is harmless. As a script, for bash <<EOF, where a quote spans
// lines. As data, for a body with an unquoted tag, where bash runs only the $( ) and backquotes.
function bodyPushes(body, depth) {
  return bodyLines(body.text).some(line => scanText(line, depth, LINE))
    || scanText(body.text, depth, SCRIPT)
    || (!body.quoted && scanText(body.text, depth, DATA));
}

function scanText(text, depth, mode) {
  if (depth > MAX_NESTING) {
    throw new Unreadable('nested too deep');
  }
  spend(text.length + SETUP_COST);
  const lexer = tokenize(text, mode, depth);
  // Only the command itself fails closed on an unbalanced quote. A rescan or a heredoc body is a guess at
  // what may run, and a guess must not block git commit -m "don't".
  if (mode === TOP && lexer.unbalanced) {
    throw new Unreadable('unbalanced quote');
  }
  return lexer.commands.some(command => commandPushes(command, depth))
    || lexer.substitutions.some(inside => scanText(inside, depth + 1, SCRIPT))
    || lexer.bodies.some(body => bodyPushes(body, depth + 1));
}

// Decision

function decide(input) {
  let command;
  try {
    command = JSON.parse(input)?.tool_input?.command;
  } catch {
    return EXIT_UNREADABLE;
  }
  if (typeof command !== 'string') {
    return EXIT_UNREADABLE;
  }
  // The floor blocks any text that holds git push once tabs, newlines and repeated spaces are folded, as the hook
  // always did, including a push in a comment, a heredoc body or a quoted argument.
  const folded = command.replace(/[\t\n\r]/g, ' ').replace(/ +/g, ' ').trim();
  if (folded === '') {
    return EXIT_UNREADABLE;
  }
  if (folded.includes('git push')) {
    return EXIT_PUSH;
  }
  // Bash cannot take a NUL in a command, so there is no reading of one to trust.
  if (command.includes('\0')) {
    return EXIT_UNREADABLE;
  }
  return scanText(command, 0, TOP) ? EXIT_PUSH : EXIT_ALLOW;
}

// The hook input is JSON that is only complete at the end of stdin, so nothing is parsed before then.
let input = '';
process.stdin.setEncoding('utf8');
process.stdin.on('data', chunk => {
  input += chunk;
});
// A stdin that cannot be read must not look like a command that is safe to run.
process.stdin.on('error', () => process.exit(EXIT_UNREADABLE));
process.stdin.on('end', () => {
  let code;
  try {
    code = decide(input);
  } catch {
    // A cap, a crafted command or a bug in this file blocks the command instead of letting it through.
    code = EXIT_UNREADABLE;
  }
  process.exit(code);
});
