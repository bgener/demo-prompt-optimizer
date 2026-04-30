# Prompt Optimizer

A local reverse proxy that rewrites vague developer prompts into precise, structured instructions before they reach expensive LLMs. It supports four rewrite backends: GitHub Models, Ollama, llamafile, and LocalAI. Zero workflow change required.

## How It Works

```
Developer => AI Tool => Proxy (:4000) => GitHub Models or Ollama or llamafile or LocalAI (rewrite) => Anthropic/OpenAI API
```

The proxy intercepts API requests, extracts the last user message, decides whether it is vague, sends only weak prompts to the configured optimizer, replaces the message, and forwards to the real API. Responses stream back unchanged.

## Quick Start

### Prerequisites

- [.NET 10 SDK](https://dotnet.microsoft.com/download)
- A GitHub token for GitHub Models, or [Ollama](https://ollama.ai), or `llamafile`, or `LocalAI`

### Setup

Default setup uses GitHub Models:

```bash
# PowerShell
$env:GITHUB_TOKEN="your-github-token"

# Build and run
dotnet build
dotnet run --project src/PromptProxy
```

If you want to keep it running without starting `dotnet run` every time, use Docker:

```bash
docker compose up -d --build
docker compose logs -f prompt-proxy
```

That keeps the proxy on `http://localhost:4000` with `restart: unless-stopped`.

Important failure mode:

- If the proxy is running but GitHub Models fails, the proxy forwards the original prompt unchanged.
- If the proxy itself is down and your client still points at `http://localhost:4000`, the request fails because nothing is listening on that port.

Docker solves startup friction. It does not provide fallback by itself.

## Manual Fallback

Use the proxy when it is up:

```powershell
$env:COPILOT_PROVIDER_BASE_URL="http://localhost:4000"
$env:COPILOT_PROVIDER_TYPE="openai"
$env:COPILOT_PROVIDER_API_KEY="YOUR_UPSTREAM_API_KEY"
copilot
```

If the proxy is down, switch Copilot CLI back to the direct provider URL:

```powershell
$env:COPILOT_PROVIDER_BASE_URL="https://api.openai.com/v1"
$env:COPILOT_PROVIDER_TYPE="openai"
$env:COPILOT_PROVIDER_API_KEY="YOUR_UPSTREAM_API_KEY"
copilot
```

For Claude Code:

```powershell
$env:ANTHROPIC_BASE_URL="http://localhost:4000"   # proxy path
claude
```

If proxy is down:

```powershell
$env:ANTHROPIC_BASE_URL="https://api.anthropic.com"   # direct path
claude
```

If you want Ollama:

```bash
# Create the optimizer model in Ollama
ollama create prompt-optimizer -f modelfiles/prompt-optimizer
```

Then change `PromptOptimizer:Provider` to `Ollama` in `src/PromptProxy/appsettings.json`.

If you want a local runtime without Ollama, set:

```json
"PromptOptimizer": {
  "Provider": "Llamafile"
},
"LocalRuntime": {
  "BaseUrl": "http://localhost:8080",
  "Model": "LLaMA_CPP",
  "ApiKey": "no-key"
}
```

Use `Provider = "LocalAI"` for LocalAI. Both local options share the same local chat endpoint shape in the demo, but they are presented separately because they are different runtime choices.

The proxy starts on `http://localhost:4000`.

### Connect Your AI Tools

| Tool                     | Configuration                                                             |
| ------------------------ | ------------------------------------------------------------------------- |
| **Claude Code**          | `export ANTHROPIC_BASE_URL=http://localhost:4000`                         |
| **Codex CLI**            | In `~/.codex/config.toml`: `openai_base_url = "http://localhost:4000"`    |
| **GitHub Copilot CLI**   | `COPILOT_PROVIDER_BASE_URL=http://localhost:4000` plus BYOK env vars      |
| **Cursor**               | Settings => Models => Override OpenAI Base URL => `http://localhost:4000` |
| **Continue.dev**         | `config.yaml`: `apiBase: http://localhost:4000/v1`                        |
| **Any OpenAI SDK app**   | `export OPENAI_BASE_URL=http://localhost:4000`                            |

No additional API key configuration needed. The proxy forwards whatever API key your tool sends in the request headers.

For Copilot CLI with an upstream OpenAI-compatible provider:

```bash
export COPILOT_PROVIDER_BASE_URL=http://localhost:4000
export COPILOT_PROVIDER_TYPE=openai
export COPILOT_PROVIDER_API_KEY=YOUR_UPSTREAM_API_KEY
copilot
```

### Why Environment Variables Instead of CLI Arguments?

If you are wondering: *"Can I do this with CLI command arguments instead of env vars?"* 

**No.** Neither the GitHub Copilot CLI nor Anthropic's Claude Code natively support passing a custom API Base URL directly via command line arguments (e.g., there is no `--proxy` or `--base-url` flag). They are built to strictly rely on standard SDK environment variables (like `COPILOT_PROVIDER_BASE_URL` or `ANTHROPIC_BASE_URL`) for endpoint overrides.

## Smart Optimization

Not every prompt gets rewritten. The proxy **skips** optimization when:

- The prompt is already well-structured (contains file paths, line numbers, code blocks)
- The prompt is a short, clear phrase ("yes", "continue", "looks good")
- The prompt has numbered steps or bullet points
- The prompt is under 20 words with no ambiguous verbs or vagueness markers like "vague", "unclear", "problem", "stuff", or "thing"

Only vague, ambiguous prompts get optimized. This avoids adding latency to prompts that are already good.

## Example

```
BEFORE (you type):  "auth busted after merge, tests red, keep patch small, don't touch ui"
AFTER  (proxy sends): "Fix the auth regression from the last merge. Keep the patch small,
limit changes to auth-related backend files, do not touch the UI, and verify the failing auth tests pass."
```

The rewrite also strips noise that wastes tokens: swear words, "please", "thank you", filler like "wtf" or "idk", excessive punctuation. The paid model does not need politeness or frustration. It needs a clear task.

```
BEFORE: "fix the auth bug you idiot!!! please and thank you"
AFTER:  "In the authentication flow, identify the failing code path and apply the smallest
fix that resolves the bug. Keep the change limited to auth-related files."
```

If a prompt is so vague that no task can be recovered, the optimizer should not invent implementation details. It rewrites the request into a clarification prompt asking for the missing task, context, goal, constraints, and desired output.

### Modifying the Prompt Behavior

The rules for how the proxy rewrites prompts are defined in the `modelfiles/prompt-optimizer` file. **You only need to edit this one file.** The C# proxy automatically crawls the directory tree, locates this file, and uses its `SYSTEM` block across all supported backends (GitHub Models, LocalRuntime, etc.). This ensures your optimization rules are single-sourced and stay in sync.

## Which Provider Is Active

Edit `src/PromptProxy/appsettings.json`:

```json
{
  "PromptOptimizer": {
    "Provider": "GitHubModels"
  },
  "GitHubModels": {
    "BaseUrl": "https://models.github.ai",
    "Model": "openai/gpt-4o-mini",
    "ApiVersion": "2026-03-10"
  },
  "LocalRuntime": {
    "BaseUrl": "http://localhost:8080",
    "Model": "LLaMA_CPP",
    "ApiKey": "no-key"
  },
  "Ollama": {
    "BaseUrl": "http://localhost:11434",
    "Model": "prompt-optimizer"
  }
}
```

Supported values:

- `GitHubModels`: hosted, simple setup, good for cheap prompt cleanup
- `Ollama`: local, private, no hosted call for rewrites
- `Llamafile`: single local binary that serves a local model on `localhost:8080`
- `LocalAI`: Docker-friendly local inference server with a web UI and local model management
- `Passthrough`: debugging mode, no optimization at all

## Bypass

Add the header `X-Skip-Optimization: true` to any request to skip optimization entirely.

## Metrics

Hit `GET /health` to see session metrics:

```json
{
  "status": "healthy",
  "metrics": {
    "requestsOptimized": 12,
    "requestsSkipped": 45,
    "totalOriginalTokens": 340,
    "totalOptimizedTokens": 520,
    "tokensSaved": -180,
    "savingsPercent": -52.9,
    "totalLatencyMs": 8400
  }
}
```

> Note: The optimized prompts are often _longer_ than the originals (negative token savings), but they produce more precise LLM responses, reducing back-and-forth iterations. The real savings come from fewer round-trips, not fewer input tokens.

## Taking the Proxy Further

Once you have a local interceptor sitting between the IDE and the provider, prompt rewriting is just the start.

### FinOps Tagging (Cost Allocation)

The proxy controls every header. It can read your local working directory, map it to a project or team, and inject an `Anthropic-Organization` or `OpenAI-Organization` billing header before forwarding. When you open the Anthropic or OpenAI dashboard, you see exactly which project or developer is burning the most tokens.

### Secrets Blocking (DLP)

The proxy sees every prompt before it leaves your machine. A fast regex check can catch secrets before they reach the cloud:

- `AKIA...` (AWS access keys)
- `ey...` (JWT tokens)
- Connection strings, private keys, `.env` file contents

If a developer accidentally highlights a file containing production secrets and asks the AI to fix it, the proxy drops the request and returns an error. The secret never leaves the local machine.

### Bounded Context (Local RAG)

If a user asks "how do we do logging here?", the proxy can detect the intent, silently read a local `architecture.md` or `CONVENTIONS.md` file, and append it to the system prompt. Automatic context injection without a vector database.

### Prompt Caching

The same vague patterns come up repeatedly. Cache the optimized version to avoid another rewrite call for something the proxy already cleaned up yesterday.

## Real Screenshots To Capture

If you want article screenshots that look real, do not fake them. Capture these from a live run:

1. The client override.
   Example for Claude Code:

   ```bash
   export ANTHROPIC_BASE_URL=http://localhost:4000
   claude
   ```

   Example for Copilot CLI:

   ```bash
   export COPILOT_PROVIDER_BASE_URL=http://localhost:4000
   export COPILOT_PROVIDER_TYPE=openai
   export COPILOT_PROVIDER_API_KEY=YOUR_UPSTREAM_API_KEY
   copilot
   ```

2. The messy prompt in the client:

   ```text
   auth busted after merge, tests red, keep patch small, don't touch ui
   ```

3. The proxy terminal after the request.
   You want the log lines with:
   - original prompt
   - optimized prompt
   - latency

4. The health check right after that:

   ```bash
   curl http://localhost:4000/health
   ```

That set is enough to show the full story without inventing screenshots.

## Configuration

For GitHub Models, the proxy looks for a token in:

- `GitHubModels:Token`
- `GITHUB_TOKEN`
- `GH_MODELS_TOKEN`
- `GITHUB_MODELS_TOKEN`

If no token is found or the request fails, the proxy logs a warning and forwards the original prompt unchanged.

## What You Can See in GitHub Models

GitHub Models gives you the hosted inference endpoint and GitHub-side usage/billing controls, but for request-by-request input/output visibility you should treat the proxy as your main observability layer.

That is why this demo logs:

- the original prompt
- the optimized prompt
- latency
- session metrics on `/health`

For this use case, that local proxy log is the practical place to inspect in/out traffic.

## Why Not Transformers.js

I explored that path because the Hugging Face browser demo is interesting. But for this repo it adds a fifth runtime shape and more moving parts for little practical gain.

For this proxy, four options are enough:

- GitHub Models
- Ollama
- llamafile
- LocalAI

## Llamafile

`llamafile` is the lightest "single file" option. It bundles a local model runtime and serves a local API on `localhost:8080`.

Example:

```bash
# Windows PowerShell
curl -L -o qwen3.llamafile.exe https://github.com/Mozilla-Ocho/llamafile/releases/download/0.8.17/llamafile-0.8.17
.\qwen3.llamafile.exe

# Linux/macOS with a model-specific llamafile
curl -LO https://huggingface.co/Mozilla-Ocho/llamafile/resolve/main/Qwen3.5-0.8B-Q8_0.llamafile
chmod +x Qwen3.5-0.8B-Q8_0.llamafile
./Qwen3.5-0.8B-Q8_0.llamafile
```

When it starts, open `http://localhost:8080`. The local API is also available there.

Then set:

```json
"PromptOptimizer": {
  "Provider": "llamafile"
},
"LocalRuntime": {
  "BaseUrl": "http://localhost:8080",
  "Model": "LLaMA_CPP",
  "ApiKey": "no-key"
}
```

Why it fits this demo:

- one file
- local by default
- easy to explain in an article
- good when you want "no Ollama, no Docker, just run this binary"

## LocalAI

LocalAI is not OpenAI cloud. It is an open-source local inference server. The simple mental model is:

- you run it on your machine or in Docker
- it manages local models
- it exposes a chat API on `localhost`
- your tools or proxy call it like any other local service

LocalAI quick start with Docker:

```bash
docker run -p 8080:8080 --name local-ai -ti localai/localai:latest-cpu
```

Then open `http://localhost:8080` in your browser. LocalAI includes a web interface where you can install models and inspect what is running.

What to expect on first boot:

- the container starts quickly
- LocalAI may then download backend components before it is fully ready
- `GET /readyz` can return an empty reply until that first boot work finishes
- after the UI appears, install a text model from the Models page before using it as the prompt rewrite backend

The proxy config is:

```json
"PromptOptimizer": {
  "Provider": "LocalAI"
},
"LocalRuntime": {
  "BaseUrl": "http://localhost:8080",
  "Model": "llama-3.2-1b-instruct:q4_k_m",
  "ApiKey": "no-key"
}
```

Why LocalAI is useful:

- Docker-first setup
- local web UI
- local model gallery and install flow
- multiple model families
- better if you want more than one local model or want a broader self-hosted setup

## What "OpenAI-Compatible" Meant

That name was the source of confusion, so the demo no longer exposes it as a public provider name.

It did **not** mean "call OpenAI cloud."

It only meant the local server used the same HTTP request and response shape as `/v1/chat/completions`. That is just the wire format.

Both `llamafile` and `LocalAI` can expose that local API shape, so the demo uses one shared local implementation under the hood, but the user-facing provider names are now explicit.

## Which Option I Would Pick

- `llamafile`: best if you want the simplest no-install local binary
- `LocalAI`: best if you want Docker and a broader local API surface
- `Ollama`: best if you already use it and want the least surprise
- `GitHubModels`: best if you want the smallest hosted setup

## Testing

```bash
# Run all tests
dotnet test

# Run with verbose output
dotnet test --verbosity normal
```

## Project Structure

```
src/PromptProxy/
├── Program.cs                     # DI + routing
├── ProxyMiddleware.cs             # Intercept => optimize => forward
├── Services/
│   ├── IPromptOptimizer.cs        # Interface
│   ├── GitHubModelsPromptOptimizer.cs  # Calls GitHub Models
│   ├── OllamaPromptOptimizer.cs   # Calls Ollama
│   ├── LocalRuntimePromptOptimizer.cs  # Calls local runtimes used by llamafile and LocalAI
│   ├── PassthroughOptimizer.cs    # No-op for testing
│   └── PromptAnalyzer.cs          # Should we optimize this prompt?
└── Metrics/
    └── TokenMetrics.cs            # Token counting + session stats

tests/PromptProxy.Tests/
├── PromptAnalyzerTests.cs         # Unit: optimization decision logic
├── TokenMetricsTests.cs           # Unit: metric tracking
└── ProxyIntegrationTests.cs       # Integration: full middleware pipeline

modelfiles/
└── prompt-optimizer               # Ollama Modelfile
```
