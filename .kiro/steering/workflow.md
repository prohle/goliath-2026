# Workflow — how to spend as few credits as possible

One task per turn. Verify with one command. Read a file once. Targeted writes only.

- The web build verifies with `npm test` and `npm run dev`; add a check to the harness rather than
  running commands by hand.
- The Unity side verifies with the batch-mode build command once it exists; until then, C# compiles
  via `dotnet build` where possible and the entrant runs the editor.
- Never tune after seeing a result you dislike twice in a row — report and stop.
