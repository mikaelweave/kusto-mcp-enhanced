# Kusto MCP Enhanced

Config-driven [MCP](https://modelcontextprotocol.io/) server for Azure Data Explorer (Kusto). Tools are declared in YAML/JSON config instead of hardcoded C# methods — no code changes needed to add, modify, or remove tools.

## Why This Exists

LLMs are good at reasoning but unreliable at writing correct KQL. They get column names wrong, forget filters, use wrong time syntax, and can accidentally run destructive commands. This server addresses that by letting you define **parameterized query templates** in config, so the LLM picks parameters — not KQL.

## Architecture

The server is ~1,800 lines of C# implementing six layers:

| Layer | Purpose |
|---|---|
| **Template renderer** | Mustache-like `{{param}}`, `{{#if}}...{{/if}}`, dot-notation into JSON objects |
| **Computed parameters** | `switch/case` that injects KQL clauses based on enum parameter values |
| **Condition evaluator** | `&&`, `\|\|`, `==`, `!=` to conditionally include/exclude query blocks |
| **Parameter validator** | Type coercion, range/pattern/enum validation, `@now-24h` magic dates |
| **Safety validator** | Regex blocklist for `.set`, `.drop`, `.alter`, `.delete`, etc. |
| **Result formatter** | Markdown table or JSON output from query results |

### Tool Types

- **`templated`** — Parameterized KQL templates with conditional query blocks, computed parameters, and multi-query orchestration. One tool call can execute multiple queries and merge results.
- **`raw_query`** — Pass-through KQL execution with safety validation. For exploratory queries the templates don't cover.
- **`schema_inspect`** — Returns table schema and a sample row. Helps the LLM understand table structure before writing queries.

## MCP Shim vs. Agent Skills — When to Use What

### What the MCP shim gives you

1. **Deterministic query construction.** A templated tool with `errorType=http, startTime=@now-6h` produces the exact same KQL every time. The queries embed hard-won operational knowledge — the right columns, joins, and filters.

2. **Safety enforcement at the transport layer.** The blocklist runs after template rendering but before execution. A skill would need to either trust the LLM not to `.drop` a table, or re-implement the same blocklist as a soft prompt constraint.

3. **Multi-query orchestration in a single tool call.** A templated tool can run multiple conditional queries and merge results — no round-trips.

4. **Schema hints baked into tool descriptions.** `schemaTips` get injected into the MCP tool description, so the LLM knows column names before calling the tool.

5. **Zero-code onboarding.** New tools are added by editing YAML — no C#, no redeployment.

### What an agent skill gives you instead

1. **Reasoning over results.** This shim returns raw tables. A skill can chain: query → analyze → decide next query → drill down. The shim has no feedback loop.

2. **Dynamic query construction.** Templates break down for novel/exploratory queries. That's why `raw_query` exists — but at that point you've lost the structure. A skill with good schema context can compose queries the YAML author never anticipated.

3. **No custom code.** A skill is a markdown file with instructions. This shim is a compiled C# application with NuGet dependencies and runtime hosting.

4. **Cross-tool workflows.** A skill naturally chains multiple operations. The MCP shim exposes isolated tools — the LLM orchestrates between them, but the shim has no workflow concept.

### The core question

**It depends on how much you trust the LLM to write correct KQL.**

- **Narrow, well-defined domain** with known tables, columns, and query patterns → templated tools are strictly better. The LLM picks parameters, not KQL.
- **Exploratory use case** where users ask novel questions → templates are a straitjacket. You need `raw_query` anyway, which is functionally what a skill provides.

### Hybrid approach (recommended)

```
Agent Skill (reasoning + orchestration)
  ├── uses MCP shim for known patterns (templated tools)
  └── falls back to raw KQL for novel queries (with safety rules in skill prompt)
```

A skill can replace the *orchestration* layer (conditional logic, parameter routing) because LLMs do that naturally. But a skill should **not** replace the *execution* layer (connection management, auth, safety blocklist, result formatting) — that belongs in a server.

### Simplest viable MCP server

If you lean toward the skill-first approach, the minimal MCP server is **3 tools**: `run_query`, `get_schema`, and `list_tables` — with the safety blocklist. Move all domain knowledge (query templates, schema tips, conditional logic) into the skill prompt. The LLM already knows how to do `if errorType == 'http' then add | where StatusCode >= 400`.

The templated tools are essentially **canned queries disguised as structured tools**. They're valuable when you want zero LLM discretion over query construction. But for most agent use cases where you want the LLM to reason, the YAML templates actively prevent that.

## Build

```bash
dotnet restore KustoMcp/KustoMcp.csproj --ignore-failed-sources
dotnet build KustoMcp/KustoMcp.csproj --no-restore
```

## Run

```bash
dotnet run --project KustoMcp/KustoMcp.csproj -- --config KustoMcp/Examples/basic-errors.yaml
```

Or via environment variable:

```bash
KUSTO_MCP_CONFIG=KustoMcp/Examples/basic-errors.yaml \
  dotnet run --project KustoMcp/KustoMcp.csproj
```

## Config

- YAML (via `YamlDotNet`) and JSON (`.json` extension) are both supported.
- Pass config via `--config <path>`, the `KUSTO_MCP_CONFIG` environment variable, or place a `kusto-mcp-config.yaml` in the working directory.

## Examples

- `KustoMcp/Examples/basic-errors.yaml` — minimal single-cluster setup
- `KustoMcp/Examples/multi-cluster-full.yaml` — full multi-cluster setup with pagination, computed parameters, and multiple tool types
- `kusto-mcp-config.yaml` — default config stub
