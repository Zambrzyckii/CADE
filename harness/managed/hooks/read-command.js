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
    // Input that is not JSON, or has no tool_input, would otherwise read as an empty command and be allowed.
    process.exit(1);
  }
  // Only a non-empty string can be matched against the push patterns, so anything else is refused.
  if (typeof command !== "string" || command === "") {
    process.exit(1);
  }
  // The process ends by itself after the write, which lets a long command flush through the pipe.
  process.stdout.write(command);
});
