# Security

Revit Script Runner exists to run code inside Revit. Please read this before you use it on models
that matter.

## What a script can do

A script can do anything your Windows user can do: change the model, read and write files, start
programs and use the network. A Dynamo Python node has the same rights. The runner **is not a
sandbox** and cannot make an untrusted script safe.

Protection comes from deciding which code runs, checking its effect first, and keeping a record.

## What is protected

| Risk | Protection |
|---|---|
| Access from another computer | There is no network port. The add-in listens on a Windows named pipe. |
| Access by another Windows user | The pipe and the session file are restricted to the current user. |
| Another program sending requests | Every request needs a 32-byte random token, created each time the listener starts. It is never logged. |
| A script that damages the model | Dry runs, rollback on any error, a limit on changed elements, blocked documents, and undo. |
| Code nobody reviewed | Inline code can be switched off, so that only files from chosen folders run. |
| Not knowing what happened | Every script, request and result is stored in the run log. |
| Data leaving your PC | The add-in and the MCP server make no outbound connections. |

## What is not protected

- **Other software running as your Windows user.** It can read the session file, including the token.
- **Side effects outside the model.** Files, exports and network calls are not rolled back.
- **A script that hides what it does.** The check before a run looks for common mistakes. It is not a
  security filter.
- **What your AI provider receives.** Results go to your agent and can contain project data. How that
  data is handled depends on the agent and provider you use.
- **Harmful instructions in project data.** An agent may read text from a model or file that tries to
  influence it. Review what it proposes before you allow a commit.

## Recommendations

1. Work on copies of models until your scripts and settings are proven.
2. For project models, use the [model-work preset](docs/CONFIGURATION.md) so that every commit needs a
   dry run.
3. For client or production models, switch off inline code and allow only a reviewed script folder.
4. Save the model before an agent session starts.
5. Stop the Listener in Revit's *Script Runner* panel when you do not need it.
6. Clean up the run log in `%LOCALAPPDATA%\RevitScriptRunner\runs` if it holds confidential data.

## Reporting a vulnerability

Please do not post details in a public issue. Use *Report a vulnerability* on the repository's
Security tab. If that button is not available, open an issue that only asks for a private contact.
Only the latest release receives fixes.
