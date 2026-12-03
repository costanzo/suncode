INSERT INTO llm_model (
    model_id, provider_id, display_name, request_model,
    context_tokens, auto_compact_tokens, max_output_tokens,
    supports_streaming, supports_tool_use, supports_vision,
    supports_structured_output, supports_cancellation, supports_reasoning_effort, supports_computer_use,
    enabled, sort_order, created_at, updated_at, reasoning_efforts
) VALUES
    ('deepseek-v4-flash', 'deepseek', 'DeepSeek V4.1 Flash 1017', 'deepseek-flash', 1000000, 983616, 384000, 1, 1, 1, 0, 1, 1, 1, 1, 10, '2026-08-19T00:00:00.000Z', '2026-12-03T00:00:00.000Z', 'low,high,max'),
    ('deepseek-v4-pro', 'deepseek', 'DeepSeek V4 Pro', 'deepseek-v4-pro', 1000000, 983616, 128000, 1, 1, 0, 0, 1, 0, 0, 1, 20, '2026-08-19T00:00:00.000Z', '2026-08-19T00:00:00.000Z', ''),
    ('qwen4-max', 'qwen', 'Qwen4 Max', 'qwen4-max', 991808, 975424, 262144, 1, 1, 1, 1, 1, 1, 0, 1, 24, '2026-12-03T00:00:00.000Z', '2026-12-03T00:00:00.000Z', 'low,high,xhigh'),
    ('qwen3.8-max', 'qwen', 'Qwen3.8 Max', 'qwen3.8-max', 1000000, 983616, 131072, 1, 1, 1, 1, 1, 0, 0, 1, 25, '2026-10-08T00:00:00.000Z', '2026-10-08T00:00:00.000Z', ''),
    ('qwen3.8-flash', 'qwen', 'Qwen3.8 Flash', 'qwen3.8-flash', 1000000, 983616, 131072, 1, 1, 1, 1, 1, 0, 0, 1, 26, '2026-10-08T00:00:00.000Z', '2026-10-08T00:00:00.000Z', ''),
    ('glm-5.2', 'zhipu', 'GLM 5.2', 'glm-5.2', 1000000, 983616, 128000, 1, 1, 0, 0, 1, 1, 0, 1, 30, '2026-08-19T00:00:00.000Z', '2026-08-19T00:00:00.000Z', 'high,max'),
    ('glm-5.3', 'zhipu', 'GLM 5.3', 'glm-5.3', 1000000, 983616, 128000, 1, 1, 0, 0, 1, 1, 0, 1, 40, '2026-08-19T00:00:00.000Z', '2026-08-19T00:00:00.000Z', 'low,high,max'),
    ('glm-5.3-flash', 'zhipu', 'GLM 5.3 Flash', 'glm-5.3-flash', 1000000, 983616, 128000, 1, 1, 1, 1, 1, 1, 0, 1, 45, '2026-11-07T00:00:00.000Z', '2026-11-07T00:00:00.000Z', 'low,high,max'),
    ('gpt-6.2-astra', 'openai', 'GPT 6.2 Astra', 'gpt-6.2-astra', 922000, 905616, 128000, 1, 1, 1, 1, 1, 1, 0, 1, 46, '2026-12-03T00:00:00.000Z', '2026-12-03T00:00:00.000Z', 'low,medium,high,xhigh,max'),
    ('gpt-6.2-sol', 'openai', 'GPT 6.2 Sol', 'gpt-6.2-sol', 922000, 905616, 128000, 1, 1, 1, 1, 1, 1, 0, 1, 47, '2026-12-03T00:00:00.000Z', '2026-12-03T00:00:00.000Z', 'low,medium,high,xhigh,max'),
    ('gpt-6.1-terra', 'openai', 'GPT 6.1 Terra', 'gpt-6.1-terra', 1050000, 1033616, 128000, 1, 1, 1, 1, 1, 1, 0, 1, 48, '2026-12-03T00:00:00.000Z', '2026-12-03T00:00:00.000Z', 'none,low,medium,high,xhigh,max'),
    ('gpt-6-luna', 'openai', 'GPT 6 Luna', 'gpt-6-luna', 1050000, 1033616, 128000, 1, 1, 1, 1, 1, 1, 0, 1, 49, '2026-12-03T00:00:00.000Z', '2026-12-03T00:00:00.000Z', 'none,low,medium,high,xhigh,max'),
    ('gpt-5.6-sol', 'openai', 'GPT 5.6 SOL', 'gpt-5.6-sol', 1048576, 1032192, 128000, 1, 1, 1, 1, 1, 1, 1, 1, 50, '2026-08-19T00:00:00.000Z', '2026-08-19T00:00:00.000Z', 'none,low,medium,high,xhigh,max'),
    ('gpt-5.5', 'openai', 'GPT 5.6 Terra (legacy SunCode ID)', 'gpt-5.6-terra', 1048576, 1032192, 128000, 1, 1, 1, 1, 1, 1, 1, 1, 60, '2026-08-19T00:00:00.000Z', '2026-08-19T00:00:00.000Z', 'none,low,medium,high,xhigh,max'),
    ('kimi-k3.1-pro', 'kimi', 'Kimi K3.1 Pro', 'kimi-k3.1-pro', 1048576, 1032192, NULL, 1, 1, 1, 1, 1, 1, 0, 1, 68, '2026-12-03T00:00:00.000Z', '2026-12-03T00:00:00.000Z', 'low,high,max'),
    ('kimi-k3.1-pro-highspeed', 'kimi', 'Kimi K3.1 Pro Highspeed', 'kimi-k3.1-pro-highspeed', 1048576, 1032192, NULL, 1, 1, 1, 1, 1, 1, 0, 1, 69, '2026-12-03T00:00:00.000Z', '2026-12-03T00:00:00.000Z', 'low,high,max'),
    ('kimi-k2.7-code', 'kimi', 'Kimi K2.7 Code', 'kimi-k2.7-code', 262144, 245760, 32768, 1, 1, 1, 0, 1, 0, 1, 1, 70, '2026-08-19T00:00:00.000Z', '2026-08-19T00:00:00.000Z', ''),
    ('kimi-k3', 'kimi', 'Kimi K3', 'kimi-k3', 1000000, 983616, 262144, 1, 1, 1, 0, 1, 1, 1, 1, 80, '2026-08-19T00:00:00.000Z', '2026-08-19T00:00:00.000Z', 'low,high,max'),
    ('claude-opus-5', 'claude', 'Claude Opus 5', 'claude-opus-5', 1000000, 983616, 128000, 1, 1, 1, 1, 1, 1, 1, 1, 90, '2026-08-19T00:00:00.000Z', '2026-08-19T00:00:00.000Z', 'low,medium,high,xhigh,max'),
    ('claude-sonnet-5', 'claude', 'Claude Sonnet 5', 'claude-sonnet-5', 1000000, 983616, 128000, 1, 1, 1, 1, 1, 1, 1, 1, 100, '2026-08-19T00:00:00.000Z', '2026-08-19T00:00:00.000Z', 'low,medium,high,xhigh,max'),
    ('gemini-3.6-flash', 'gemini', 'Gemini 3.6 Flash', 'gemini-3.6-flash', 1048576, 1032192, 65536, 1, 1, 1, 1, 1, 1, 1, 1, 110, '2026-08-19T00:00:00.000Z', '2026-08-19T00:00:00.000Z', 'minimal,low,medium,high'),
    ('gemini-3.8-flash', 'gemini', 'Gemini 3.8 Flash', 'gemini-3.8-flash', 1048576, 1032192, 65536, 1, 1, 1, 1, 1, 1, 1, 1, 109, '2026-10-12T00:00:00.000Z', '2026-10-12T00:00:00.000Z', 'low,medium,high'),
    ('grok-4.7', 'xai', 'Grok 4.7', 'grok-4.7', 500000, 483616, NULL, 1, 1, 1, 1, 1, 1, 0, 1, 130, '2026-10-12T00:00:00.000Z', '2026-10-12T00:00:00.000Z', 'low,medium,high,xhigh'),
    ('grok-4.6', 'xai', 'Grok 4.6', 'grok-4.6', 500000, 483616, NULL, 1, 1, 1, 1, 1, 1, 0, 1, 140, '2026-10-12T00:00:00.000Z', '2026-10-12T00:00:00.000Z', 'low,medium,high,xhigh'),
    ('grok-4.5', 'xai', 'Grok 4.5', 'grok-4.5', 500000, 483616, NULL, 1, 1, 1, 1, 1, 1, 0, 1, 150, '2026-10-12T00:00:00.000Z', '2026-10-12T00:00:00.000Z', 'low,medium,high'),
    ('grok-4.3', 'xai', 'Grok 4.3', 'grok-4.3', 1000000, 983616, NULL, 1, 1, 1, 1, 1, 1, 0, 1, 160, '2026-10-12T00:00:00.000Z', '2026-10-12T00:00:00.000Z', 'none,low,medium,high,xhigh'),
    ('grok-build-0.1', 'xai', 'Grok Build 0.1', 'grok-build-0.1', 256000, 239616, NULL, 1, 1, 1, 1, 1, 0, 0, 0, 170, '2026-10-12T00:00:00.000Z', '2026-12-03T00:00:00.000Z', ''),
    ('MiniMax-M4', 'minimax', 'MiniMax M4', 'MiniMax-M4', 1000000, 983616, NULL, 1, 1, 0, 0, 1, 1, 0, 1, 178, '2026-12-03T00:00:00.000Z', '2026-12-03T00:00:00.000Z', 'low,medium,high,xhigh,max'),
    ('MiniMax-M3.1-Flash', 'minimax', 'MiniMax M3.1 Flash', 'MiniMax-M3.1-Flash', 1000000, 983616, NULL, 1, 1, 1, 0, 1, 1, 0, 1, 179, '2026-12-03T00:00:00.000Z', '2026-12-03T00:00:00.000Z', 'low,medium,high,xhigh,max'),
    ('MiniMax-M3.1-Flash-Preview', 'minimax', 'MiniMax M3.1 Flash Preview (M Plan)', 'MiniMax-M3.1-Flash-Preview', 1000000, 983616, NULL, 1, 1, 1, 0, 1, 1, 0, 1, 180, '2026-10-12T00:00:00.000Z', '2026-10-12T00:00:00.000Z', 'low,medium,high,xhigh,max'),
    ('MiniMax-M3', 'minimax', 'MiniMax M3', 'MiniMax-M3', 1000000, 983616, NULL, 1, 1, 1, 0, 1, 0, 0, 1, 190, '2026-10-12T00:00:00.000Z', '2026-10-12T00:00:00.000Z', ''),
    ('muse-wonder-1.0', 'meta', 'Muse Wonder 1.0 (Preview)', 'muse-wonder-1.0', 1048576, 1032192, NULL, 1, 1, 1, 1, 1, 1, 0, 1, 200, '2026-10-12T00:00:00.000Z', '2026-10-12T00:00:00.000Z', 'minimal,low,medium,high,xhigh,max'),
    ('muse-spark-1.3', 'meta', 'Muse Spark 1.3', 'muse-spark-1.3', 1048576, 1032192, 131072, 1, 1, 1, 1, 1, 1, 0, 1, 210, '2026-10-12T00:00:00.000Z', '2026-10-12T00:00:00.000Z', 'minimal,low,medium,high,xhigh,max'),
    ('muse-ember-1.0', 'meta', 'Muse Ember 1.0', 'muse-ember-1.0', 1048576, 1032192, 524288, 1, 1, 1, 1, 1, 1, 0, 1, 215, '2026-12-03T00:00:00.000Z', '2026-12-03T00:00:00.000Z', 'minimal,low,medium,high,xhigh,max'),
    ('mimo-v2.6-pro', 'mimo', 'MiMo V2.6 Pro', 'mimo-v2.6-pro', 1048576, 1032192, 131072, 1, 1, 1, 1, 1, 1, 0, 1, 220, '2026-10-12T00:00:00.000Z', '2026-10-12T00:00:00.000Z', 'none,high'),
    ('mimo-v2.6-flash', 'mimo', 'MiMo V2.6 Flash', 'mimo-v2.6-flash', 1048576, 1032192, 131072, 1, 1, 1, 1, 1, 1, 0, 1, 230, '2026-10-12T00:00:00.000Z', '2026-10-12T00:00:00.000Z', 'none,high'),
    ('mimo-v2.6-pro-ultraspeed', 'mimo', 'MiMo V2.6 Pro UltraSpeed (Limited Access)', 'mimo-v2.6-pro-ultraspeed', 1048576, 1032192, 131072, 1, 1, 1, 1, 1, 1, 0, 1, 235, '2026-12-03T00:00:00.000Z', '2026-12-03T00:00:00.000Z', 'none,high'),
    ('hy4', 'tencent', 'Tencent Hy4', 'hy4', 960000, 943616, 64000, 1, 1, 1, 1, 1, 0, 0, 1, 238, '2026-12-03T00:00:00.000Z', '2026-12-03T00:00:00.000Z', ''),
    ('hy4-flash', 'tencent', 'Tencent Hy4 Flash', 'hy4-flash', 960000, 943616, 64000, 1, 1, 1, 1, 1, 0, 0, 1, 239, '2026-12-03T00:00:00.000Z', '2026-12-03T00:00:00.000Z', ''),
    ('hy4-preview', 'tencent', 'Tencent Hy4 preview', 'hy4-preview', 1048576, 1032192, 64000, 1, 1, 0, 1, 1, 0, 0, 1, 240, '2026-10-18T00:00:00.000Z', '2026-10-18T00:00:00.000Z', '')
ON CONFLICT(model_id) DO UPDATE SET
    display_name = excluded.display_name,
    request_model = excluded.request_model,
    context_tokens = excluded.context_tokens,
    auto_compact_tokens = excluded.auto_compact_tokens,
    max_output_tokens = excluded.max_output_tokens,
    supports_streaming = excluded.supports_streaming,
    supports_tool_use = excluded.supports_tool_use,
    supports_vision = excluded.supports_vision,
    supports_structured_output = excluded.supports_structured_output,
    supports_cancellation = excluded.supports_cancellation,
    supports_reasoning_effort = excluded.supports_reasoning_effort,
    supports_computer_use = excluded.supports_computer_use,
    reasoning_efforts = excluded.reasoning_efforts,
    enabled = excluded.enabled,
    sort_order = excluded.sort_order,
    updated_at = excluded.updated_at;

-- Replace the retired SunCode ID while retaining historical turn/call identities.
UPDATE session
SET model_id = 'gemini-3.8-flash',
    reasoning_effort = CASE WHEN reasoning_effort = 'minimal' THEN 'low' ELSE reasoning_effort END,
    updated_at = '2026-10-12T00:00:00.000Z'
WHERE model_id = 'gemini-3.5';

UPDATE configuration
SET value_json = '"gemini-3.8-flash"', updated_at = '2026-10-12T00:00:00.000Z'
WHERE key = 'default_model' AND json_extract(value_json, '$') = 'gemini-3.5';

DELETE FROM llm_model WHERE model_id = 'gemini-3.5' AND provider_id = 'gemini';
