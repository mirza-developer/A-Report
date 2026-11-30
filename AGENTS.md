# Guidance for repository agents

Start with [README.md](README.md), [ARCHITECTURE.md](ARCHITECTURE.md), [ART_FORMAT.md](ART_FORMAT.md), [TESTING.md](TESTING.md), and [STATUS.md](STATUS.md). Read [DESIGN.md](DESIGN.md) for designer changes. Documentation describes the observed implementation and last recorded verification; inspect the current source, tests and worktree before relying on it.

## Working conventions

- Preserve existing user changes. Inspect `git status --short` before editing, and do not assume the last commit includes the user's working tree.
- The solution contains four source projects and three test projects. The WPF application is Windows-only; its view-model project and Core are portable. See the architecture map for dependencies and extension points.
- Keep `.art` backward compatibility in mind: version 1 loads, while saves emit version 2. Changes to model types, serializer, validation, layout or rendering should be considered together; add regression tests for affected formats and behavior.
- Preserve body versus band/repeater-relative coordinate systems and undo/redo when changing designer interactions. The WPF canvas is a design preview, not the PDF renderer.
- Treat importer messages as diagnostics, not a visual-fidelity guarantee. Do not claim support for excluded features without implementing and verifying it.
- Use existing tests and targeted project commands in [TESTING.md](TESTING.md); escalate as needed. Interactive WPF, renderer comparisons and remote workflows are separate from automated unit tests. Do not trigger publishing or push tags without explicit authorization.
- Update related documentation when behavior, limitations or verification status changes. Do not record a check as passed unless it was actually run, and identify its platform and any unavailable assets.

When handing this repository to another agent, include uncommitted changes if applicable, the desired task, the platform and SDK, any permitted sample inputs, and the latest actual test and CI results. Do not share confidential reports, customer data or credentials without authorization.
