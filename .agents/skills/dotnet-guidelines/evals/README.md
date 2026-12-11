# Trigger evals

`trigger-evals.json` contains 20 realistic prompts: 10 that should load this skill, and 10 near-miss negatives that should not. It is formatted for the skill-creator's `run_loop.py`:

```bash
cd /path/to/skill-creator
python3 -m scripts.run_loop \
  --eval-set /path/to/dotnet-guidelines/evals/trigger-evals.json \
  --skill-path /path/to/dotnet-guidelines \
  --model <model-id> \
  --runs-per-query 3 \
  --max-iterations 5 \
  --results-dir ./trigger-results
```

## What the set covers

Most positives don't say "guidelines" or "style", because people rarely do. They quote a compiler or SDK error, describe a review or refactor, or ask a design question about C# or .NET. They cover:

- a `NETSDK1045` target framework error
- reviewing a diff that changes public API, including an optional parameter
- a `CA1416` platform warning on macOS
- whether to keep a `net8.0` target
- refactoring null-forgiving operators, nesting, and `catch (Exception)`
- writing a first xUnit test project
- what to put in `global.json`
- a `CS9124` primary constructor warning
- C# 14 extension blocks against classic extension methods
- a UI freeze from `.Result`

The negatives are adjacent but out of scope: Kotlin to Swift, a Rust borrow error, a README, Python CI, Go concurrency, a TypeScript optional error, a Godot `.gitignore`, a Swift `Sendable` question, clangd setup, and Java to Kotlin. The Swift question checks that this skill doesn't take over from swift-guidelines.

## Status

The JSON parses and has 10 positives and 10 negatives. The trigger rate has **not** been measured yet. Run the loop above and record the results here.

When running through a harness other than `claude`, count a trigger only when the event stream shows a skill call naming `dotnet-guidelines` or a read of its `SKILL.md`. Don't count a final answer that just mentions the skill.
