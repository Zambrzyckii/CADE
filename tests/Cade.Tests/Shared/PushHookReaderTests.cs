using System.Diagnostics;
using System.Globalization;
using System.Runtime.Versioning;
using System.Text;
using System.Text.Json.Nodes;

namespace Cade.Tests.Shared;

[SupportedOSPlatform("linux")]
public sealed class PushHookReaderTests
{
    private static readonly TimeSpan ReadTimeout = TimeSpan.FromMinutes(1);

    private static readonly ExpectedExit Allowed = new("0", code => code == 0);
    private static readonly ExpectedExit Unreadable = new("1", code => code == 1);
    private static readonly ExpectedExit Blocked = new("2", code => code == 2);
    private static readonly ExpectedExit NonZero = new("non-zero", code => code != 0);

    [Fact]
    public void Reader_gives_every_row_its_expected_exit_code()
    {
        var groups = Groups();
        var mismatches = new List<string>();
        foreach (var (group, rows) in groups)
        {
            foreach (var row in rows)
            {
                var code = Read(row.Input);
                if (code is null || !row.Expected.Matches(code.Value))
                {
                    var actual = code?.ToString(CultureInfo.InvariantCulture) ?? "none within a minute";
                    mismatches.Add($"  {group}, '{row.Name}': exit {actual}, expected {row.Expected.Text}");
                }
            }
        }

        Assert.True(
            mismatches.Count == 0,
            $"harness/managed/hooks/read-command.js gives another exit code than expected for {mismatches.Count} of "
            + $"{groups.Sum(group => group.Rows.Length)} rows.\n"
            + string.Join("\n", mismatches));
    }

    private static (string Group, Row[] Rows)[] Groups() =>
    [
        ("the eighteen hook rows of verify-sandbox-image.sh",
        [
            Command(Blocked, "git push origin HEAD"),
            Command(Blocked, "git -C . push origin HEAD"),
            Command(Allowed, "git status"),
            Command(Blocked, "git\tpush origin HEAD"),
            Json("not json", Unreadable, "not json"),
            Named("tamper row, reader part: git push origin HEAD", Blocked, "git push origin HEAD"),
            Command(Blocked, """git "push" origin HEAD"""),
            Command(Blocked, """git pu\sh origin HEAD"""),
            Command(Blocked, "git $'push' origin HEAD"),
            Command(Blocked, "FOO=1 git push origin HEAD"),
            Command(Blocked, "env git push origin HEAD"),
            Command(Blocked, "bash -c \"git push origin HEAD\""),
            Command(Blocked, "true\ngit push origin HEAD"),
            Command(Blocked, "git --git-dir .git push origin HEAD"),
            Command(Blocked, "cat <<< \"EOF\"\ngit -C . push origin HEAD"),
            Command(Allowed, "git log && cat push.log"),
            Command(Allowed, "cat <<EOF\ndon't stop\nEOF"),
            Command(Allowed, "git status # it's fine"),
        ]),
        ("the floor",
        [
            Command(Blocked, "git  push origin HEAD"),
        ]),
        ("controller rulings, blocked",
        [
            Command(Blocked, "git \\\npush origin HEAD"),
            Command(Blocked, """git $"push" origin HEAD"""),
            Command(Blocked, """git $'pu\x73h' origin HEAD"""),
            Command(Blocked, """git $'\160ush' origin HEAD"""),
            Command(Blocked, "git $'push' origin HEAD"),
            Command(Blocked, "git {push,} origin HEAD"),
            Command(Blocked, "git pu{s,}h origin HEAD"),
            Command(Blocked, """/usr/bin/git "push" origin HEAD"""),
            Command(Blocked, "\\git \"push\""),
            Command(Blocked, "git $sub origin"),
            Command(Blocked, """git "$sub" origin"""),
            Command(Blocked, "git $(echo push)"),
            Command(Blocked, "git pu?h"),
            Command(Blocked, """eval git '"push"'"""),
            Command(Blocked, "bash <<EOF\ngit \"push\" origin HEAD\nEOF"),
            Command(Blocked, "cat <<EOF\n$(git \"push\")\nEOF"),
            Command(Blocked, """printf 'git "push"' | sh"""),
            Command(Blocked, """bash -c 'git "push"'"""),
            Command(Blocked, "true # it's\ngit \"push\" origin HEAD # '"),
            Command(Blocked, "true # x \\\ngit \"push\" origin HEAD"),
            Command(Blocked, "git pu{s..s}h origin HEAD"),
            Command(Blocked, """{g..g}it "push" origin HEAD"""),
            Command(Blocked, "/usr/lib/git-core/git-push origin HEAD"),
            Command(Blocked, "git send-pack origin HEAD"),
            Command(Blocked, "git subtree push --prefix x origin main"),
            Command(Blocked, "git lfs push origin main"),
            Command(Blocked, "git --attr-source HEAD push origin HEAD"),
            Command(Blocked, "git --unknown-flag push origin HEAD"),
        ]),
        ("caps",
        [
            Named("git {a,b} x40 push", NonZero, "git " + Repeat("{a,b}", 40) + "push"),
            Named("echo {a,b} x40", NonZero, "echo " + Repeat("{a,b}", 40)),
            Command(NonZero, "echo {1..99999999999}"),
            Named("bash -c nested 14 deep around git \"push\"", NonZero, Nested("bash -c", 14)),
            Named("eval nested 14 deep around git \"push\"", NonZero, Nested("eval", 14)),
            Named("bash -c nested 3 deep around git \"push\"", Blocked, Nested("bash -c", 3)),
            Named("git, sixty unknown options, status", Allowed, "git " + Repeat("--x ", 60) + "status"),
            Named("echo ${x:- nested 20 deep", Unreadable, "echo " + Repeat("${x:-", 20) + "x" + Repeat("}", 20)),
            Named("ls @( nested 20 deep", Unreadable, "ls " + Repeat("@(", 20) + "x" + Repeat(")", 20)),
            Named("three nested ${ and two nested extglob groups", Allowed, "echo ${a:-${b:-${c:-x}}} @(a|@(b|c))"),
            Named("ls ?(x) x30, 2^30 extglob names", Unreadable, "ls " + Repeat("?(x)", 30)),
        ]),
        ("allowed",
        [
            Command(Allowed, "git --no-pager stash push"),
            Command(Allowed, "git -C . status"),
            Command(Allowed, "git commit -m \"first line\nsecond line\""),
            Command(Allowed, "node -e 'console.log(1)\nconsole.log(2)'"),
            Command(Allowed, "git stash push"),
            Command(Allowed, "git log push.log"),
            Command(Allowed, "git help push"),
            Command(Allowed, "echo \"pu\\sh\""),
            Command(Allowed, "git status"),
            Command(Allowed, "ls -la"),
            Command(Allowed, "cat <<'EOF'\nit's a \"note\"\nEOF"),
            Command(Allowed, "npm test && git diff"),
            Command(Allowed, "git commit -m \"don't break it\""),
        ]),
        ("unreadable",
        [
            Command(Unreadable, """git "push"""),
            Json("empty command", Unreadable, """{"tool_name":"Bash","tool_input":{"command":""}}"""),
            Json("command of only spaces", Unreadable, """{"tool_name":"Bash","tool_input":{"command":"   "}}"""),
            Json("no tool_input", Unreadable, """{"tool_name":"Bash"}"""),
            Json("command is a number", Unreadable, """{"tool_name":"Bash","tool_input":{"command":42}}"""),
            Json("command holds U+0000", Unreadable, """{"tool_name":"Bash","tool_input":{"command":"git pu\u0000sh"}}"""),
        ]),
        ("advisor rows, blocked",
        [
            Command(Blocked, """git 2>/dev/null "push" origin HEAD"""),
            Command(Blocked, "git >/dev/null \"push\""),
            Command(Blocked, "git </dev/null \"push\""),
            Command(Blocked, "git &>x \"push\""),
            Command(Blocked, "git <<<x \"push\""),
            Command(Blocked, "git>x \"push\""),
            Command(Blocked, "{git,push} origin HEAD"),
            Command(Blocked, """git $'pu\0x'sh origin HEAD"""),
            Command(Blocked, "cat <<EOF\nit's $(git \"push\")\nEOF"),
            Command(Blocked, "bash <<EOF\necho 'a\nb'; git \"push\" origin HEAD\nEOF"),
            Command(Blocked, "cat <<A <<B\na\nA\nit's\nB\ngit \"push\" origin HEAD"),
            Command(Blocked, "echo \"$({git,push})\""),
            Command(Blocked, """/usr/bin/gi? "push" origin HEAD"""),
            Command(Blocked, "/usr/lib/git-core/gi?-push origin HEAD"),
            Command(Blocked, "git http-push origin HEAD"),
            Command(Blocked, "git subtree -P x push origin main"),
        ]),
        ("self-review rows, blocked",
        [
            Command(Blocked, "git \\\n  \"push\" origin HEAD"),
            Command(Blocked, "g\\\nit \"push\" origin HEAD"),
            Command(Blocked, "echo \"a\nb\" && git \"push\" origin HEAD"),
            Command(Blocked, """git $"pu"sh origin HEAD"""),
            Command(Blocked, """git $'\u0070ush' origin HEAD"""),
            Command(Blocked, """git $'\U00000070ush' origin HEAD"""),
            Command(Blocked, """git $'\x70\x75'sh origin HEAD"""),
            Command(Blocked, """git p"u"s\h origin HEAD"""),
            Command(Blocked, "git {status,push} origin HEAD"),
            Command(Blocked, "git pu{a..z}h origin HEAD"),
            Command(Blocked, """~/bin/git "push" origin HEAD"""),
            Command(Blocked, "\"/usr/bin/git\" \"push\""),
            Command(Blocked, "/usr/lib/git-core/git-send-pack origin HEAD"),
            Command(Blocked, "git-subtree push --prefix x origin main"),
            Command(Blocked, "git `echo push`"),
            Command(Blocked, "git `true`push origin HEAD"),
            Command(Blocked, "git $(true)push origin HEAD"),
            Command(Blocked, """git$IFS"push" origin HEAD"""),
            Command(Blocked, "git${IFS}push origin HEAD"),
            Command(Blocked, """eval 'git' '"pu'sh'"'"""),
            Command(Blocked, """echo git \"push\" | sh"""),
            Command(Blocked, "bash -c '{git,push}'"),
            Command(Blocked, """sudo -u nobody git "push" origin HEAD"""),
            Command(Blocked, """timeout 5 git "push" origin HEAD"""),
            Command(Blocked, """command git "push" origin HEAD"""),
            Command(Blocked, """(git "push" origin HEAD)"""),
            Command(Blocked, """{ git "push" origin HEAD; }"""),
            Command(Blocked, """if true; then git "push"; fi"""),
            Command(Blocked, """x=$(git "push" origin HEAD)"""),
            Command(Blocked, """diff <(git "push") /dev/null"""),
            Command(Blocked, """git -p "push" origin HEAD"""),
            Command(Blocked, "git --no-pager -c a=b -C . \"push\""),
            Command(Blocked, "git --git-dir=.git \"push\""),
            Command(Blocked, "git -- push"),
            Command(Blocked, "git -c {a=b,push}"),
            Command(Blocked, "cat <<-EOF\n\t$(git \"push\")\n\tEOF"),
            Command(Blocked, "cat <<EOF\n# $(git \"push\")\nEOF"),
            Command(Blocked, "x=$(cat <<EOF\ninside\nEOF)\ngit \"push\" origin HEAD"),
            Command(Blocked, """echo $((1<<2)); git "push" origin HEAD"""),
            Command(Blocked, "echo $((1<<2))\necho '\n'&&{git,push}"),
            Command(Blocked, "git ${x:-push}"),
            Command(Blocked, """echo ${x:-$(git "push")}"""),
            Command(Blocked, """bash -c 'git "$0"' push"""),
            Command(Blocked, "git lfs \"$x\""),
            Command(Blocked, """X="'" eval git '"push"'"""),
            Command(Blocked, "cat <<EOF | bash\ngit \"push\"\nEOF"),
            Command(Blocked, "git 2>&1 \"push\""),
            Command(Blocked, "git >| x \"push\""),

            Command(Blocked, "git --namespace <(true) push origin HEAD"),
            Command(Blocked, "git --namespace=<(true) push origin HEAD"),
            Command(Blocked, "git --work-tree <(true) \"push\""),
            Command(Blocked, """cat >(git "push")"""),
            Command(Blocked, """git -C "$(echo .)" push"""),
            Command(Blocked, "$'git' \"push\""),
            Command(Blocked, "git -C. push origin HEAD"),
            Command(Blocked, "exec -a x /usr/bin/g\\it \"push\""),
            Command(Blocked, """f() { git "$@"; }; f push"""),
            Command(Blocked, "git {'push',x}"),
            Named("""echo "git $x" (accepted over-block named in the docs)""", Blocked, "echo \"git $x\""),
            Command(Blocked, "git\\\n \"push\" origin HEAD"),
            Command(Blocked, """git $"p"u$"sh" origin HEAD"""),
            Command(Blocked, """git $'\u0070\u0075\u0073\u0068' origin HEAD"""),
            Command(Blocked, "git {pu,x}sh origin HEAD"),
            Command(Blocked, "git {p..p}ush origin HEAD"),
            Command(Blocked, """./git "push" origin HEAD"""),
            Command(Blocked, """../bin/git "push" origin HEAD"""),
            Command(Blocked, "git ${cmd}"),
            Command(Blocked, "git pu[s]h origin HEAD"),
            Command(Blocked, "eval \"git\" \"'push'\""),
            Command(Blocked, "bash <<-EOF\n\tgit \"push\" origin HEAD\n\tEOF"),
            Command(Blocked, """echo "#" ; git "push" origin HEAD"""),
            Command(Blocked, "git-send-pack origin HEAD"),
            Command(Blocked, """git --bare "push" origin HEAD"""),
            Command(Blocked, """git -C x -C y "push" origin HEAD"""),
            Named(
                """git "pu\sh" origin HEAD (accepted over-block, the whole command read back is git pu\sh)""",
                Blocked,
                """git "pu\sh" origin HEAD"""),
            // The bypass classes that the advisor's reviews found, a ${...} or an expansion that spells git, an
            // extglob group that names git or push and !(...).
            Command(Blocked, "${x:-git} push origin HEAD"),
            Command(Blocked, """${x-git} "push" origin HEAD"""),
            Command(Blocked, "\"${x:-git}\" \"push\" origin HEAD"),
            Command(Blocked, """${x:-git "push"} origin HEAD"""),
            Command(Blocked, "${x:-/usr/bin/git} \"push\""),
            Command(Blocked, "x=a; ${x/a/git} \"push\""),
            Command(Blocked, """${x}git "push" origin HEAD"""),
            Command(Blocked, """$(true)git "push" origin HEAD"""),
            Command(Blocked, "\"${x:-$(git \"push\")}\""),
            Command(Blocked, "shopt -s extglob\n/usr/bin/@(git) \"push\" origin HEAD"),
            Command(Blocked, "shopt -s extglob\ngit @(push) origin HEAD"),
            Command(Blocked, "shopt -s extglob\ngit +(push) origin HEAD"),
            Command(Blocked, """!(git "push")"""),
            Command(Blocked, "shopt -s extglob\n/usr/lib/git-core/git-@(push|x) origin HEAD"),
            Command(Blocked, "shopt -s extglob\n/usr/bin/?(git) \"push\""),
            Command(Blocked, """${x:-"g"it} "push" origin HEAD"""),
            Command(Blocked, """${x:-gi''t} "push" origin HEAD"""),
            Command(Blocked, """${x:-g\it} "push" origin HEAD"""),
            Command(Blocked, """${x:-$'\x67it'} "push" origin HEAD"""),
            Command(Blocked, "shopt -s extglob\n/usr/bin/@(\"git\") \"push\" origin HEAD"),
            Command(Blocked, "shopt -s extglob\n/usr/bin/@(g\\it) \"push\" origin HEAD"),
            Command(Blocked, "shopt -s extglob\n/usr/bin/@(gi''t) \"push\" origin HEAD"),
            Command(Blocked, """/usr/{bin,local}/${x:-git} "push" origin HEAD"""),
            Command(Blocked, """${x:-${y:-git}} "push" origin HEAD"""),
            Command(Blocked, "${x:-git-push} origin HEAD"),
            Command(Blocked, """${x:-a; git "push"} origin HEAD"""),
            Command(Blocked, """${x:-g"i"t} "push" origin HEAD"""),
            Command(Blocked, "${x:+git} \"push\""),
            Command(Blocked, "${x:=git} \"push\""),
            Command(Blocked, "\"${x:-$HOME/../usr/bin/git}\" \"push\""),
            Command(Blocked, "shopt -s extglob\n/usr/bin/*(git) \"push\""),
            Command(Blocked, "shopt -s extglob\n/usr/bin/@(git|x) \"push\""),
            Command(Blocked, "shopt -s extglob\ngit @(\"push\") origin"),
            Command(Blocked, "git ${x:-push} origin HEAD"),
            Named(
                "find -exec grep -l git {} + (accepted over-block, {} after the word git)",
                Blocked,
                """find . -name "*.cs" -exec grep -l git {} +"""),
            Command(Blocked, "shopt -s extglob\n/usr/bin/git?(x) \"push\" origin HEAD"),
            Command(Blocked, "shopt -s extglob\n/usr/bin/git*(x) \"push\" origin HEAD"),
            Command(Blocked, "shopt -s extglob\n/usr/bin/@(g)@(it) \"push\" origin HEAD"),
            Command(Blocked, "shopt -s extglob\n/usr/bin/g@(i)@(t) \"push\" origin HEAD"),
            Command(Blocked, "shopt -s extglob\n/usr/bin/@(@(git)) \"push\" origin HEAD"),
            Command(Blocked, "${x:-/usr/lib/git-core/git}-push origin HEAD"),
        ]),
        ("self-review rows, allowed",
        [
            Command(Allowed, "git status"),
            Command(Allowed, """git -C "$repo" status"""),
            Command(Allowed, "git log --oneline -5 | cat"),
            Command(Allowed, "git diff --stat HEAD~1"),
            Command(Allowed, "git add -A && git commit -m \"Fix the push docs\""),
            Command(Allowed, "git commit -m 'Block a quoted push in the hook'"),
            Command(Allowed, "git stash push -m \"wip\""),
            Command(Allowed, "git -c core.pager=cat log"),
            Command(Allowed, """echo "$HOME" && ls ~/bin"""),
            Command(Allowed, """for f in *.cs; do echo "$f"; done"""),
            Command(Allowed, "ls *"),
            Command(Allowed, "ls *.sh"),
            Command(Allowed, "rm -f build/*.o"),
            Command(Allowed, "mkdir -p src/{api,web}/{models,views}"),
            Command(Allowed, "echo {1..100}"),
            Command(Allowed, "awk '{print $1}' file.txt"),
            Command(Allowed, """sed -e 's/'"'"'/"/g' x"""),
            Command(Allowed, """echo "it's" && echo $'it\'s'"""),
            Command(Allowed, "python3 - <<'EOF'\nprint(\"don't push\")\nEOF"),
            Command(
                Allowed,
                "cat > notes.md <<EOF\n# Notes\nWe don't push from the sandbox.\nUse `git status` and $(date).\nEOF"),
            Command(Allowed, """dotnet test --filter "Category!=Docker" 2>&1 | tail -5"""),
            Command(Allowed, """grep -rn "push" src/ | head"""),
            Command(Allowed, "npm run build -- --configuration production"),
            Command(Allowed, "echo $((1<<2))"),
            Command(Allowed, "echo ${#PATH} ${PATH//:/ }"),
            Command(Allowed, "echo \"${x:-\"a b\"}\""),
            Command(Allowed, """case "$x" in a) echo a;; *) echo b;; esac"""),
            Command(Allowed, """git log --format="%H %s" -1"""),
            Command(Allowed, "git rev-parse --abbrev-ref HEAD"),
            Command(Allowed, "git branch --show-current"),
            Command(Allowed, "git -c alias.x=status x"),
            Command(Allowed, "git commit -m \"$(cat <<'EOF'\nFix it\n\nIt's done.\nEOF\n)\""),
            Command(Allowed, "git log --grep=push"),
            Command(Allowed, "git fetch origin && git status -sb"),
            Command(Allowed, "export PATH=$HOME/.local/bin:$PATH"),
            Command(Allowed, "test -f x || echo \"no file\""),
            Command(Allowed, "git commit -m \"don't stop\""),
            Command(Allowed, "git \"pu\nsh\""),
            Command(Allowed, "git commit -m \"Fix #12\""),
            Command(Allowed, """git log --grep "push" --oneline"""),
            Command(Allowed, "ls ./git-hooks/ && cat .git/config"),
            Command(Allowed, "cat git-push.md"),
            Command(Allowed, "git -C ../repo log -1"),
            Command(Allowed, "cd /tmp && git init"),
            Command(Allowed, "git-lfs install"),
            Command(Allowed, """cd "${repo:-.}" && git status"""),
            Command(Allowed, """cp "${HOME}/.gitconfig" /tmp/"""),
            Command(Allowed, "echo \"${GIT_DIR:-.git}\""),
            Command(Allowed, "shopt -s extglob\nls !(*.txt)"),
            Command(Allowed, "f() { echo hi; }"),
            Command(Allowed, "rsync -a \"${SRC:-$HOME/git}/\" \"$DEST\""),
            Command(Allowed, "ls \"$HOME/git-hooks\""),
            Command(Allowed, "ls \"${dir}git-hooks\""),
            Command(Allowed, "cat \"$HOME/git-notes.txt\""),
            Command(Allowed, "echo \"${x:-.git}\" \"$y\""),
            Command(Allowed, "shopt -s extglob\nls @(\")\")x *.txt"),
            Command(Allowed, """echo "${x:-git}" status"""),
            Command(Allowed, "echo $(( 1 + 2 ))"),
            Command(Allowed, "arr=( a b ) && echo \"${arr[@]}\""),
            Command(Allowed, "[[ $x == @(a|b) ]] && echo yes"),
            Command(Allowed, "case $x in @(a|b)) echo hit;; esac"),
            Command(Allowed, "git log --format='%H %s' -n 5"),
            Command(Allowed, "dotnet test --filter \"FullyQualifiedName~Push\""),
            Command(Allowed, "echo \"${PATH//:/ }\""),
            Command(Allowed, "x=${x%/*} && cd \"$x\""),
            Command(Allowed, "ls ${HOME}/git-repos"),
            Command(Allowed, "git status && echo \"${BRANCH:-main}\""),
            Command(Allowed, """for f in src/*.cs; do wc -l "$f"; done"""),
            Command(Allowed, "git diff --stat HEAD~1 -- \"${dir:-.}\""),
            Command(Allowed, "printf \"%s\\n\" \"${@:2}\""),
            Command(Allowed, "echo ${!prefix*} ${#arr[@]}"),
            Command(Allowed, "[[ $x == @(a|b)@(c|d) ]] && echo yes"),
            Command(Allowed, "ls ${x:-git}-hooks"),
            Command(Allowed, "echo \"${x:-'a}'}\""),
            Command(Allowed, """echo ${#arr[@]} ${arr[0]} ${x//\//-}"""),
            Command(Allowed, "a=(one two) && echo \"${a[@]}\""),
            Command(Allowed, """git -C "${REPO:-.}" log -1"""),
            Command(Allowed, "cp \"${GIT_DIR:-.git}/config\" \"$backup\""),
            Command(Allowed, "echo \"${github_token:+set}\" \"$x\""),
            Named(
                """cp -r "${repo:-git}" "$dest" (accepted over-block, a default naming git before a changing word)""",
                Blocked,
                "cp -r \"${repo:-git}\" \"$dest\""),
            Named("""echo "${x:-don't}" (bash also stops at the open quote)""", Unreadable, "echo \"${x:-don't}\""),
            Named("echo ${x (unclosed)", Unreadable, "echo ${x"),
            Named("ls @(a (unclosed)", Unreadable, "ls @(a"),
            Command(Allowed, "diff <(git log) <(git status)"),
            Command(Allowed, """while read -r l; do echo "$l"; done < <(git status)"""),
            Named(
                """git $'\x20push' (accepted over-block, the whole command read back is git  push)""",
                Blocked,
                """git $'\x20push'"""),
            Command(Allowed, "x=$(case a in a) echo;; esac)"),
            Command(Allowed, "echo ${x:-'}'}"),
            Named("a 10000 line heredoc of C#, about 580 KB", Allowed, LongHeredoc()),
        ]),
    ];

    private static Row Command(ExpectedExit expected, string command)
    {
        var name = command.Replace("\n", @"\n", StringComparison.Ordinal).Replace("\t", @"\t", StringComparison.Ordinal);
        return new Row(name, expected, HookInput(command));
    }

    private static Row Json(string name, ExpectedExit expected, string json) => new(name, expected, json);

    private static Row Named(string name, ExpectedExit expected, string command) => new(name, expected, HookInput(command));

    private static string HookInput(string command) =>
        new JsonObject
        {
            ["tool_name"] = "Bash",
            ["tool_input"] = new JsonObject { ["command"] = command },
        }.ToJsonString();

    private static string Repeat(string text, int count) => string.Concat(Enumerable.Repeat(text, count));

    private static string Nested(string wrapper, int depth)
    {
        var command = "git \"push\"";
        for (var level = 0; level < depth; level++)
        {
            command = wrapper + " " + ShellQuote(command);
        }

        return command;
    }

    // The quoting of bash's printf %q for the only special characters Nested meets, a space, a double quote and a backslash.
    private static string ShellQuote(string text) =>
        string.Concat(text.Select(character => character is ' ' or '"' or '\\' ? "\\" + character : character.ToString()));

    private static string LongHeredoc() =>
        "cat > src/Big.cs <<'EOF'\n" + Repeat("""    Console.WriteLine($"Item {i}: it's \"done\"");""" + "\n", 10000) + "EOF";

    private static int? Read(string input)
    {
        var start = new ProcessStartInfo("node")
        {
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardInputEncoding = new UTF8Encoding(false),
        };
        start.ArgumentList.Add(Path.Combine(RepositoryRoot.Path, "harness", "managed", "hooks", "read-command.js"));

        using var process = Process.Start(start)!;
        _ = process.StandardOutput.ReadToEndAsync();
        _ = process.StandardError.ReadToEndAsync();
        process.StandardInput.Write(input);
        process.StandardInput.Close();
        if (!process.WaitForExit(ReadTimeout))
        {
            process.Kill(entireProcessTree: true);
            return null;
        }

        return process.ExitCode;
    }

    private sealed record Row(string Name, ExpectedExit Expected, string Input);

    private sealed record ExpectedExit(string Text, Func<int, bool> Matches);
}
