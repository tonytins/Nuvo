# Nuvo's docs

These pages explain how Nuvo is put together and why it works the way it does. They're for anyone reading the code
or thinking of changing it. To build Nuvo and send a change, start with [CONTRIBUTING](../CONTRIBUTING.md).

| Page | What it covers |
| --- | --- |
| [Architecture](architecture.md) | The three parts, the app, its logic, and the renderer, and what each folder holds. |
| [Principles](principles.md) | The rules every change keeps: never crash, never lose work, and what you see is what you mean. |
| [Design language](design-language.md) | How Nuvo looks and speaks: the title bar, color roles, and the words table. |
| [Templates](templates.md) | Core 1 and Core 2, the site templates, and what they test in the renderer. |
| [Roadmap](roadmap.md) | Where Nuvo is headed. |

Elsewhere in the repository:

- [PageMake's README](../PageMake/README.md): the renderer's requests, the CSS it reads, and its limits.
- [REVIEW](../REVIEW.md): the checklist a change is reviewed against.
- [AGENTS](../AGENTS.md): the short form of the rules, for AI coding agents.

The docs describe what works today. When a change makes one of them untrue, the same change fixes it.
