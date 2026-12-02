---
name: ai-engineering
description: Use when building features powered by LLMs or ML, such as chat, RAG, agents, tool calling, structured extraction, embeddings, evals, MCP servers or prompt design. Covers model selection, prompt engineering, retrieval, guardrails, cost and latency control, and evaluation.
---

# AI / LLM Engineering

## Choose the simplest thing that works
1. A **single well-written prompt** with structured output.
2. **Prompt chaining or routing:** fixed steps, each easy to test.
3. **RAG:** when the model needs private or fresh knowledge.
4. **Agent loop with tools:** only when the steps cannot be known in advance.

Each step up adds latency, cost and failure modes. Justify it in an ADR.

## Model selection
Look up current model IDs and pricing in the provider's docs. They change often, so never rely on memory.
- Frontier models (Claude Opus/Sonnet, Gemini Pro, GPT) for reasoning, coding and complex tool use.
- Small/fast models (Claude Haiku, Gemini Flash, small open models) for classification, extraction,
  routing and high volume.
- Use provider SDKs or the Vercel AI SDK for streaming, tools and structured output. Keep the model ID
  in configuration.

## Prompt engineering
- Give the model a clear role and task, with the **context it actually needs** and an explicit output
  format.
- Use XML-style tags or clear sections to separate instructions from data. Put long documents first and
  the question last.
- Few-shot examples should be diverse and representative, not copies of one pattern.
- Ask for structured output with a JSON schema or tool definition, and validate it with zod/pydantic.
  Retry on validation failure with the error message.
- Use prompt caching for large stable prefixes (system prompt, documents) to cut cost and latency.

## RAG
- Chunk on semantic boundaries (headings, paragraphs) at roughly 300–800 tokens with overlap, and store
  metadata (source, section, date, permissions).
- **Hybrid retrieval** (BM25 + vectors) followed by a **reranker** beats pure vector search. Filter by
  metadata and permissions *before* retrieval.
- Have the model cite sources, and say "I don't know" when the context lacks the answer.
- Evaluate retrieval separately (recall@k) from generation (faithfulness, answer relevance).

## Agents and tools
- Tools have precise names, descriptions, typed parameters and helpful error messages. The model reads
  them like docs.
- Limit iterations and spend. Log every step (trace). Keep a human in the loop for destructive actions.
- Treat tool results and retrieved content as untrusted input (prompt injection), and never escalate
  permissions based on them.
- MCP: expose capabilities as small, composable tools; validate inputs; and return concise, structured
  results.

## Evals (non-negotiable)
- Build a **golden dataset** (30–200 real cases, including edge cases and adversarial ones) before tuning
  prompts.
- Grade with code checks first (exact match, schema validity, contains), then an LLM-as-judge with a
  rubric, spot-checked by humans.
- Run evals in CI on prompt or model changes and track scores over time. Log the eval results in
  `TEST-LOG.md`.

## Production concerns
Stream responses for UX. Set timeouts and fallback models. Rate-limit and cap token budgets per user.
Cache deterministic calls. Log prompts and outputs (with PII redaction) for debugging. Monitor cost per
request, latency and the failure or refusal rate.
