// The hook input is JSON that is only complete at the end of stdin, so nothing is parsed before then.
let input = "";
process.stdin.setEncoding("utf8");
process.stdin.on("data", chunk => {
  input += chunk;
});
// A stdin that cannot be read must not look like a command that is safe to run.
process.stdin.on("error", () => process.exit(1));
process.stdin.on("end", () => {
  let command;
  try {
    command = JSON.parse(input).tool_input?.command;
  } catch {
    // Input that is not JSON, and the JSON value null, throw here. Both must read as a failure, not as a command that is safe.
    process.exit(1);
  }
  // Only a string can be matched against the push patterns, so anything else is refused.
  if (typeof command !== "string") {
    process.exit(1);
  }
  // A tab, newline or carriage return between git and push would pass the shell patterns, so they become single spaces here, where no agent-controlled PATH can reach.
  command = command.replace(/[\t\n\r]/g, " ").replace(/ +/g, " ").trim();
  // An empty command has nothing to match, and allowing it would let an unreadable input through.
  if (command === "") {
    process.exit(1);
  }
  // The process ends by itself after the write, which lets a long command flush through the pipe.
  process.stdout.write(command);
});
