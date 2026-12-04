---
trigger: always_on
---

# Context Memory Protocol (Project Glitchborn)

Follow these rules in every conversation for this repository:

1. **Always Read First:** At the start of every new conversation — before analyzing code, inspecting scenes, or editing any file — read `CONTEXT.md` at the project root to load current architecture, status, dependencies, and constraints.
2. **Always Update Automatically:** After any meaningful project change (new or deleted script, refactor, bug fix, scene/prefab/MCP modification, package change, or milestone completion), automatically update `CONTEXT.md` without waiting for the user to ask. Keep `Current Status`, `Recent Changes`, `Active Tasks / Next Steps`, and `Known Issues / Constraints` accurate.
3. **Keep Under 200 Lines:** Strictly keep `CONTEXT.md` under 200 lines at all times by condensing or rolling up older `Recent Changes` entries and keeping bullet points concise.
4. **Respect Project Constraints:** Honor Unity 6 (`6000.6.6f1`) API compatibility, exact C# filename = class name matching, and dependency verification before modifying or overwriting any working script.
