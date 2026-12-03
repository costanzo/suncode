# Providers and Models

**Status:** Implemented and focused-tested

The Rust agent owns the model catalog, provider routes, and wire adapters. Clients read providers and models through `list_models` and never contact a provider or open SQLite directly.

Website wording must distinguish seeded catalog entries and fixture-tested adapters from authenticated provider conformance. The dated vendor references below record prior catalog research, not a fresh availability or compatibility guarantee. Recheck vendor model IDs, access plans, endpoint protocols, and live tool loops before publishing exact model counts or "works with every provider" claims. In particular, a provider's OpenAI-compatible Chat Completions endpoint does not establish Responses API support.

## Catalog and custom models

- Providers and models are rows in `llm_model_provider` and `llm_model`. Each provider row names a required `adapter_type`: `openai` for OpenAI Responses-compatible endpoints, `chat_completions` for Tencent Hunyuan Chat Completions endpoints, or `anthropic` for the built-in Claude Messages route.
- Model rows carry request identifiers, context and auto-compaction limits, an optional output limit, capability flags (streaming, tool use, vision, structured output, cancellation, reasoning effort, Computer Use), and the advertised `reasoning_efforts` list.
- Custom providers come from two sources: persisted rows using a built-in adapter, or trusted `Arc<dyn LlmProvider>` implementations registered in-process by a Rust host. The registry registers a provider and its models atomically and rejects duplicate model identifiers. Dynamic plugins and third-party adapter loading are not supported. There is no SDK method to add, remove, enable, or reorder providers or models.

## December 2026 catalog refresh

On 2026-12-03 the seed gained 13 selectable models. A fresh database has 39 selectable models across twelve providers and a disabled historical Grok Build row. Existing provider endpoints, credentials, and saved model names are preserved by seeding. Model limits in the SDK represent usable input limits when a vendor publishes separate input and context limits. The new rows reserve 16,384 tokens for automatic compaction.

| Provider | Added request IDs | API and capability notes |
| --- | --- | --- |
| Qwen | `qwen4-max` | Responses accepts distinct `low`, `high`, and `xhigh` efforts. The input limit is 991,808. The 262,144-token output cap includes thinking under the default reasoning mode. [Alibaba model documentation](https://help.aliyun.com/zh/model-studio/qwen4-max), [Responses reference](https://help.aliyun.com/zh/model-studio/qwen-api-via-openai-responses) |
| OpenAI | `gpt-6.2-astra`, `gpt-6.2-sol`, `gpt-6.1-terra`, `gpt-6-luna` | Function calling uses Responses. The 6.2 models reject `none` and accept up to 922,000 input tokens in a 1,050,000-token context window. The four output limits are 128,000. [OpenAI models](https://developers.openai.com/api/docs/models), [Astra limits](https://developers.openai.com/api/docs/models/gpt-6.2-astra), [Sol limits](https://developers.openai.com/api/docs/models/gpt-6.2-sol) |
| Kimi | `kimi-k3.1-pro`, `kimi-k3.1-pro-highspeed` | Both use the Moonshot Responses endpoint and offer `low`, `high`, and `max`. No separate output cap was established. [Kimi model list](https://platform.kimi.ai/docs/models), [Responses integration](https://platform.kimi.ai/docs/guide/codex-kimi) |
| MiniMax | `MiniMax-M4`, `MiniMax-M3.1-Flash` | Both use Responses with always-on reasoning and five effort levels. M3.1 Flash is the generally available successor to the preview. M4 advertises text input pending multimodal verification. [MiniMax model list](https://platform.minimax.io/docs/guides/models-intro), [Responses reference](https://platform.minimax.io/docs/api-reference/responses-create) |
| Meta | `muse-ember-1.0` | Standard mode on Responses, with 1,048,576 context tokens and 524,288 output tokens. [Muse Ember](https://dev.meta.ai/docs/muse-ember) |
| Xiaomi MiMo | `mimo-v2.6-pro-ultraspeed` | Responses supports reserved API quota or limited TokenPlan Pro and Max access. The provider endpoint and key must match the access plan. [MiMo Responses reference](https://mimo.mi.com/docs/en-US/api/chat/responses), [MiMo platform updates](https://mimo.mi.com/docs/en-US/updates/feature/platform) |
| Tencent Hunyuan | `hy4`, `hy4-flash` | Chat Completions with a TokenHub key. Both accept images and function tools, with a 960K input limit and a 64K output limit. Tencent schedules the older `hy4-preview` to retire on December 7, 2026. [TokenHub model list](https://cloud.tencent.com/document/product/1823/130051), [API compatibility](https://cloud.tencent.com/document/product/1823/130079) |

DeepSeek already serves the V4.1 Flash 1017 revision through `deepseek-flash`. The seed updates its label and keeps the original SunCode ID. xAI retired `grok-build-0.1` on November 19. The seed disables its selectable route and retains the historical ID. `grok-4.7` remains the flagship public text model. [DeepSeek changelog](https://api-docs.deepseek.com/updates/), [xAI release notes](https://docs.grok.com/developers/release-notes)

Claude Fable 5.2, Opus 5.5, Sonnet 5.5, and Haiku 5.5 use adaptive thinking by default. Anthropic requires signed thinking blocks to be replayed with tool results. The current Messages adapter does not retain them, so these releases are outside the seeded coding catalog. [Claude model overview](https://platform.claude.com/docs/en/models/overview), [Claude tool workflow](https://platform.claude.com/docs/en/build-with-claude/thinking-tool-workflows)

Google documents Gemini 4 function calling through its native APIs and OpenAI-compatible Chat Completions. Tool loops must preserve thought signatures. The current Gemini route sends Responses requests, so the seed retains its prior entries. GLM-5.4 is documented for Coding Plan, whose published integration uses different protocol settings from SunCode's current Zhipu Responses route. [Google compatibility](https://aistudio.google.com/docs/openai), [Google thought signatures](https://aistudio.google.com/docs/thought-signatures), [GLM-5.4 availability](https://docs.z.ai/guides/llm/glm-5.4)

Catalog verification covers local seeding and SDK routing. Authenticated provider requests and new models' screenshot-bearing function results require separate verification.


## Zhipu GLM 5.3 Flash catalog

The `glm-5.3-flash` model and request ID is listed as **GLM 5.3 Flash** under Zhipu GLM. The catalog configures 1,000,000 context tokens, the existing 16,384-token auto-compaction margin, 128,000 maximum output tokens, image input, streaming, function calling, structured output, client-side cancellation, and reasoning efforts `low`, `high`, and `max`. Its text parameters follow GLM 5.3, and thinking is always enabled. These capabilities were checked on 2026-11-07. [Official model documentation](https://docs.bigmodel.cn/cn/guide/models/vlm/glm-5.3-flash)

Startup seeds the entry into existing databases. The model uses the existing Zhipu endpoint, credentials, and Responses adapter. Focused tests cover catalog metadata, idempotent insertion on reopen, and SDK routing. Authenticated provider calls and screenshot-bearing function results remain unverified, so Computer Use is unadvertised.

## Gemini Flash catalog

The latest stable Flash entry is `gemini-3.8-flash`, verified against Google's [model page](https://ai.google.dev/gemini-api/docs/models/gemini-3.8-flash) on 2026-10-12. It accepts up to 1,048,576 input tokens and 65,536 output tokens, supports vision, function calling, structured output, and reasoning levels `low`, `medium`, and `high`. `minimal` is unsupported. The previous-generation `gemini-3.6-flash` remains selectable.

The former `gemini-3.5` row used a legacy SunCode ID for wire model `gemini-3.5-flash`; the label referred to that identifier mismatch. Google's [deprecation page](https://ai.google.dev/gemini-api/docs/deprecations) currently routes `gemini-3.5-flash` to `gemini-3.6-flash` without an announced shutdown date. Startup replaces the legacy catalog row with the canonical `gemini-3.8-flash` row and updates saved session selections and scoped `default_model` settings. Migrated sessions use `low` in place of unsupported `minimal`; historical turn/call records retain their original model identifiers.

## xAI Grok catalog

The xAI provider uses `https://api.x.ai/v1` through the existing Responses adapter. Its credential and endpoint follow the same provider Settings path as other providers; credentials use the Rust-owned system store exclusively. Startup seeding adds it to existing databases without overwriting provider credential metadata or endpoint settings.

The catalog was checked against the [official xAI model list](https://docs.x.ai/developers/models) and individual model pages on 2026-10-12:

| Model / request ID | Context tokens | Selectable reasoning efforts |
| --- | --- | --- |
| `grok-4.7` | 500,000 | low, medium, high, xhigh |
| `grok-4.6` | 500,000 | low, medium, high, xhigh |
| `grok-4.5` | 500,000 | low, medium, high |
| `grok-4.3` | 1,000,000 | none, low, medium, high, xhigh |
| `grok-build-0.1` | 256,000 | none advertised |

All five originally seeded models accept text/image input, stream text, and support function calling and structured output. The December refresh disables the retired Grok Build entry. Auto-compaction reserves the existing 16,384-token margin. Output limits remain unset: the [Grok 4.7 guide](https://docs.x.ai/developers/grok-4-7) explicitly specifies no text output limit, and the other model pages do not publish separate output caps. Computer Use remains unadvertised pending verification of screenshot-bearing function results. Grok Build reasons internally but does not advertise configurable effort. The Grok 4.5 model page lists `xhigh`, but the [reasoning guide](https://docs.x.ai/developers/model-capabilities/text/reasoning) says it is treated as `high`; SunCode exposes the three distinct levels. Grok 4.7 Fast is excluded because it is unavailable on the public API. Image, video, voice, and multi-agent endpoints are outside this coding-model catalog addition.

## MiniMax and Meta catalogs

The [MiniMax model list](https://platform.minimax.io/docs/guides/models-intro) and [Meta model list](https://dev.meta.ai/docs/models) were checked on 2026-10-12. Both providers use the existing Responses adapter: MiniMax at `https://api.minimax.io/v1` and Meta at `https://api.meta.ai/v1`. Startup inserts missing providers and models without overwriting saved credentials or endpoints.

| Provider | Model / request ID | Context tokens | Output limit | Selectable reasoning efforts |
| --- | --- | --- | --- | --- |
| MiniMax | `MiniMax-M3.1-Flash-Preview` | 1,000,000 | not published | low, medium, high, xhigh, max |
| MiniMax | `MiniMax-M3` | 1,000,000 | not published | none advertised |
| Meta | `muse-wonder-1.0` | 1,048,576 | not published | minimal, low, medium, high, xhigh, max |
| Meta | `muse-spark-1.3` | 1,048,576 | 131,072 | minimal, low, medium, high, xhigh, max |

MiniMax M3.1 Flash Preview requires an [M Plan subscription key](https://platform.minimax.io/docs/m-plan/quickstart); a pay-as-you-go key does not grant access. Its display label includes this requirement. M3 was the pay-as-you-go choice at the time of the October review. The [MiniMax Responses reference](https://platform.minimax.io/docs/api-reference/responses-create) supports streaming, images, and function tools, but advertises only text output format, so structured output remains false. M3.1 always reasons and defaults to `max`; `none` is rejected. M3 defaults to reasoning off on Responses and accepts a non-`none` effort to enable it without tuning depth; SunCode does not expose configurable effort for that model. M2.7 and earlier generations are excluded because MiniMax has announced their retirement.

Muse Spark 1.3 is Meta's recommended latest Spark version. Muse Wonder 1.0 is a preview available through the public Model API in Standard mode; Wonder Full is subscription-only in Muse Code and is excluded. Both support images, function tools, structured output, streaming, and the [reasoning levels](https://dev.meta.ai/docs/reasoning) above; `none` is rejected. Spark's output limit comes from the [official quickstart](https://dev.meta.ai/docs/quickstart). Contributor variants and the self-hosted Muse Glimmer are excluded. SunCode replays local messages and tool outputs but does not preserve Meta's encrypted reasoning items across calls; each request reasons from the supplied transcript.

All four use the existing 16,384-token auto-compaction margin and client-side cancellation. Undocumented output limits remain unset. Computer Use remains unadvertised pending verification of screenshot-bearing function results. This catalog update verifies persistence and SDK routing, not live provider calls.

## Xiaomi MiMo catalog

The [official model catalog](https://mimo.mi.com/docs/en-US/quick-start/summary/model) and [Responses reference](https://mimo.mi.com/docs/en-US/api/chat/responses) were checked on 2026-10-12. Xiaomi MiMo uses `https://api.xiaomimimo.com/v1` through the existing Responses adapter with Bearer authentication. Startup adds its provider and model rows without changing existing credentials or endpoints. Token Plan subscribers must set the provider URL and key to the matching regional endpoint shown in their Xiaomi console; pay-as-you-go and subscription credentials use different base URLs.

The seeded models are `mimo-v2.6-pro` and `mimo-v2.6-flash`. Both support image input, streaming, function calls, and JSON object output. The [official OpenCode configuration](https://mimo.mi.com/docs/en-US/tokenplan/integration/opencode) specifies 1,048,576 context tokens and 131,072 output tokens; SunCode reserves the existing 16,384-token compaction margin. Computer Use remains unadvertised pending verification of screenshot-bearing function results. The December refresh adds UltraSpeed with limited access. The retired V2.5 models and speech-only endpoints remain outside this coding catalog.

Responses reasoning is enabled by default. `none` disables it; every other accepted effort enables the same reasoning behavior. SunCode exposes `none` and `high` as the two distinct states rather than advertising multiple depths. Xiaomi recommends replaying reasoning items during Responses tool loops; SunCode currently replays local messages and tool outputs without reasoning items. Live provider calls remain unverified.

## Tencent Hunyuan catalog

The [official Hy4 preview model card](https://github.com/Tencent-Hunyuan/Hy4-preview) was checked on 2026-10-18. It documents the latest flagship preview, text input, tool calling, a 1M context, and the `hy4-preview` serving ID. The [Tencent-hosted endpoint metadata](https://openrouter.ai/api/v1/models/tencent/hy4-preview/endpoints) reports 1,048,576 context tokens and a 64,000-token completion cap. SunCode retains its 16,384-token compaction margin and advertises text, streaming, tools, structured output, and client-side cancellation. Vision and Computer Use remain disabled.

The Tencent Hunyuan provider uses `https://api.hunyuan.cloud.tencent.com/v1` with Bearer authentication through the [official OpenAI-compatible interface](https://cloud.tencent.com/document/product/1729/111007). An unauthenticated route probe returns 401 on `/chat/completions` and 404 on `/responses`. The dedicated `chat_completions` adapter streams canonical messages and function calls, preserves tool-result correlations, records usage and provider identifiers, and shares the Rust-owned credential, TLS, proxy, cancellation, and transfer-progress paths. The current provider-table constraint includes `chat_completions`. Startup seeds missing Tencent rows after schema-version admission while preserving provider settings and credential metadata.

The self-hosted model card's reasoning template options and OpenRouter's normalized effort values do not establish the Tencent Cloud wire parameter. SunCode leaves hosted reasoning at the provider default and does not advertise selectable reasoning effort. Live authenticated Tencent calls remain unverified; focused tests cover HTTP request shape, stream parsing, catalog persistence, and SDK routing. The legacy provider-table migration test still expects a removed compatibility path and currently fails.

## Endpoint settings

`set_provider_endpoint(provider, endpoint)` changes the base URL of one existing provider. Rust trims whitespace and trailing slashes, accepts only absolute HTTP or HTTPS URLs with a host and no embedded credentials, query, or fragment, and rejects unknown providers. A successful update persists the URL and atomically replaces that provider's live route. Provider identity, adapter, credential, models, enabled state, and ordering stay the same. Requests already in flight finish on the route they started with. A rejected URL leaves the stored endpoint unchanged. The C ABI returns only the provider ID and the normalized endpoint. Desktop Settings edits the endpoint on each provider detail page.

## OpenAI Responses wire format

Every `adapter_type=openai` provider posts to `<endpoint>/responses`. The seeded Responses adapter routes cover DeepSeek, Qwen, Zhipu GLM, Kimi, Gemini, OpenAI, xAI, MiniMax, Meta, and Xiaomi MiMo. The catalog refresh records the outstanding Google protocol gap above. Tencent uses the separate Chat Completions adapter described above. Responses requests contain:

- canonical messages encoded as Responses `input` items, with images as `input_image` data URLs;
- function tools with `strict: false`;
- `stream: true`, `store: false`, optional `reasoning.effort`, and optional `max_output_tokens`.

SunCode never sends `previous_response_id`. The local transcript and context compaction remain the source of conversation state. `store: false` requests that the provider not store the response for API retrieval; it does not establish zero retention, no provider logging, or offline inference. Those guarantees depend on each provider's policy and account settings. A semantic SSE parser turns text deltas, function-call argument events, terminal response events, usage, request/response IDs, and errors into provider-neutral completions. Tool results are correlated by `call_id`. OpenAI built-in tools are not exposed. The OpenAI-compatible adapter accepts SunCode's ordinary `computer_*` function tools and preserves screenshot images in multimodal function results; provider-native client toolsets remain optional.

The `anthropic` adapter posts to `<endpoint>/messages` and supports the same ordinary `computer_*` function tools. Native client toolsets such as Computer Use remain available as an optional provider-specific optimization.

All built-in adapters apply the global HTTPS certificate and proxy settings described in [`network/`](../network/README.md). Credential, usage, and trace rules are covered in [`agent-phase-1/`](../agent-phase-1/README.md) and [`contracts/agent-sdk/README.md`](../../../contracts/agent-sdk/README.md).

## System-store-only provider credentials

Provider API keys persist exclusively through Rust-owned `suncode-secrets`, using macOS Keychain, Windows Credential Manager, or Linux Secret Service. The provider settings form displays the platform store, masked status, replacement input, Save, Cancel, and confirmed removal. Explicit retry checks actual OS access while preserving the unfinished draft and saved mask.

The Rust data path rejects plaintext storage modes and resolves values only from the system store. The retained C ABI mode symbols accept only `keychain`. Managed clients save a provider/key pair, and CLI `auth set PROVIDER` has no storage option. SQLite retains its existing layout and keychain references. The reserved `api_key` column receives only NULL. The user confirmed there are no plaintext keys requiring migration. Other secret-bearing configuration follows its separate contracts.

Focused checks cover data-layer round trips, replacement and removal rollback, access failures, missing entries, mode rejection, redacted SDK responses, C ABI rejection, CLI arguments, and five managed/Avalonia credential tests in both themes, two sizes, and English/Chinese. The design route has both-theme, constrained-width, three-platform wording, eight-state, keyboard, save/cancel/retry/replacement/removal coverage. Native headless renderings were compared with the specimen.

Full-suite verification still exposes four pre-existing data schema test failures and three pre-existing SDK session/tool test failures, reproduced against the unchanged source snapshot. The ordinary Avalonia test project has unrelated session-change/checkpoint compilation errors; the five credential tests run through an isolated local harness against the production project. Four CLI provider-call integration tests require an unlocked real OS credential store and are opt-in with cleanup. Real installed-platform credential authorization remains release verification.
