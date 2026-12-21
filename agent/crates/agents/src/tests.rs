use super::*;
use std::collections::BTreeSet;

#[test]
fn catalog_has_six_unique_specialists_and_one_primary() {
    let names = specialists()
        .iter()
        .map(|agent| agent.name)
        .collect::<BTreeSet<_>>();
    let ids = specialists()
        .iter()
        .map(|agent| agent.id)
        .chain([PRIMARY.id])
        .collect::<BTreeSet<_>>();
    assert_eq!(specialists().len(), 6);
    assert_eq!(names.len(), 6);
    assert_eq!(ids.len(), 7, "the primary id is distinct from specialists");
    assert!(!names.contains(PRIMARY.name));
}

#[test]
fn specialists_are_restricted_and_the_primary_is_not() {
    for agent in specialists() {
        assert!(!agent.is_primary());
        assert!(!agent.can_delegate && !agent.can_ask_user);
        assert!(!agent.can_use_external_tools && !agent.can_use_skills);
        assert_eq!(agent.model_policy, ModelPolicy::InheritParent);
        assert_eq!(agent.mcp_policy(), "Not allowed");
        let ToolScope::Only(tools) = agent.tools else {
            panic!("{} must have an explicit tool list", agent.name);
        };
        assert!(!tools.contains(&"question"));
        assert!(!tools.contains(&"delegate_agent"));
        assert!(!tools.iter().any(|tool| tool.starts_with("mcp_")));
    }
    assert!(PRIMARY.is_primary());
    assert_eq!(PRIMARY.tools, ToolScope::Catalog);
    const { assert!(PRIMARY.can_delegate && PRIMARY.can_ask_user) };
    const { assert!(PRIMARY.can_use_external_tools && PRIMARY.can_use_skills) };
    assert_eq!(PRIMARY.tool_call_limit, None);
}

#[test]
fn catalog_assigns_the_exact_role_tool_allowlists_and_limits() {
    for agent in specialists() {
        match agent.name {
            "architect-agent" | "ui-ux-agent" | "product-agent" => {
                assert_eq!(agent.tools, ToolScope::Only(READ_TOOLS));
                assert_eq!(agent.tool_call_limit, Some(32));
            }
            "swe-agent" | "qa-agent" | "sre-agent" => {
                assert_eq!(agent.tools, ToolScope::Only(IMPLEMENTATION_TOOLS));
                assert_eq!(agent.tool_call_limit, Some(64));
            }
            name => panic!("unexpected built-in agent {name}"),
        }
    }
}

#[test]
fn lookup_resolves_sessions_without_an_agent_to_the_primary() {
    assert_eq!(by_id(None), Some(&PRIMARY));
    assert_eq!(by_id(Some(PRIMARY.id)), Some(&PRIMARY));
    assert_eq!(by_id(Some("builtin.swe.v1")).unwrap().name, "swe-agent");
    assert_eq!(by_id(Some("builtin.missing.v1")), None);
    assert_eq!(specialist_by_name("qa-agent").unwrap().id, "builtin.qa.v1");
    assert_eq!(specialist_by_name("primary"), None);
    assert!(ToolScope::Catalog.allows("anything"));
    assert!(ToolScope::Only(READ_TOOLS).allows("grep"));
    assert!(!ToolScope::Only(READ_TOOLS).allows("bash"));
}

#[test]
fn the_primary_has_no_role_prompt_and_specialists_state_their_limits() {
    assert!(!PRIMARY.is_restricted());
    assert_eq!(PRIMARY.role_prompt(), None);
    assert_eq!(PRIMARY.question_continuation(), "available to the host");
    assert_eq!(
        PRIMARY.non_interactive_constraints(),
        "policy and approvals still apply"
    );

    let swe = specialist_by_name("swe-agent").unwrap();
    assert!(swe.is_restricted());
    assert_eq!(
        swe.role_prompt().unwrap(),
        format!(
            "Selected SunCode specialist: Software Engineering Agent (swe-agent). {}\nYou cannot delegate, ask the user questions, or use MCP tools. Stay within the advertised tool allowlist.",
            swe.instructions
        )
    );
    assert_eq!(swe.question_continuation(), "disabled for this specialist");
    assert_eq!(
        swe.non_interactive_constraints(),
        "specialist restrictions apply"
    );
    assert!(UNRESOLVED.is_restricted());
    assert!(UNRESOLVED.role_prompt().is_some());
}

#[test]
fn role_limits_follow_the_definition_capabilities() {
    let delegating = AgentDefinition {
        can_delegate: true,
        can_use_external_tools: true,
        ..*specialist_by_name("qa-agent").unwrap()
    };
    let role = delegating.role_prompt().unwrap();
    assert!(role.ends_with(
        "\nYou cannot ask the user questions. Stay within the advertised tool allowlist."
    ));

    let catalog_only = AgentDefinition {
        tools: ToolScope::Catalog,
        can_ask_user: true,
        ..delegating
    };
    assert!(!catalog_only.is_restricted());
    assert_eq!(
        catalog_only.role_prompt().unwrap(),
        format!(
            "Selected SunCode specialist: QA Agent (qa-agent). {}\n",
            catalog_only.instructions
        )
    );
}

#[test]
fn workflow_omits_rules_for_tools_outside_the_scope() {
    let empty = prompt::workflow(&[]);
    assert!(empty.contains("report the remaining blocker"));
    for instruction in ["bash", "File tools", "todowrite", "ask", "expected_sha256"] {
        assert!(!empty.contains(instruction));
    }
    let mut tools = names(IMPLEMENTATION_TOOLS);
    tools.push("question".into());
    let full = prompt::workflow(&tools);
    assert!(full.contains("use bash for commands that require a shell"));
    assert!(full.contains("File tools (read, write, edit, delete, glob, and grep)"));
    assert!(full.contains("For registered dependencies, use the real absolute paths"));
    assert!(full.contains("before editing"));
    assert!(full.contains("ask a focused question"));
    assert!(full.contains("focused tests"));
    assert!(full.contains("git reset --hard"));
    assert!(full.contains("ask before acting and do not widen the task"));
    assert!(full.contains("pass its latest sha256 as expected_sha256"));
    assert!(full.contains("targeted exact-text replacements"));

    let read_only = prompt::workflow(&names(READ_TOOLS));
    assert!(read_only.starts_with("SunCode coding workflow:\n"));
    assert!(
        read_only.contains("Prefer glob, grep, and read for project discovery and content search.")
    );
    assert!(read_only.contains("File tools (read, glob, and grep)"));
    assert!(read_only.contains("todowrite"));
    assert!(read_only.contains("Inspect relevant files and repository instructions."));
    assert!(!read_only.contains("bash"));
    assert!(!read_only.contains(", write"));
    assert!(!read_only.contains("edit"));
    assert!(!read_only.contains("before editing"));
    assert!(!read_only.contains("focused tests"));
    assert!(!read_only.contains("ask a focused question"));
    assert!(!read_only.contains("git reset"));
    assert!(!read_only.contains("recursive deletes"));
    assert!(!read_only.contains("expected_sha256"));
    assert!(!read_only.contains("exact-text replacements"));

    let implementation = prompt::workflow(&names(IMPLEMENTATION_TOOLS));
    assert!(implementation.contains("use bash for commands that require a shell"));
    assert!(implementation.contains("before editing"));
    assert!(implementation.contains("focused tests"));
    assert!(implementation.contains("git reset --hard"));
    assert!(implementation.contains("explain the blocker and do not widen the task"));
    assert!(implementation.contains("pass its latest sha256 as expected_sha256"));
    assert!(implementation.contains("targeted exact-text replacements"));
    assert!(!implementation.contains("ask before acting"));
    assert!(!implementation.contains("ask a focused question"));

    let read = prompt::workflow(&names(&["read"]));
    assert!(!read.contains("todowrite"));
    assert!(!read.contains("bash"));
    assert!(read.contains("Prefer read for project discovery and content search."));
    assert!(read.contains("File tools (read)"));
}

#[test]
fn model_family_guidance_stays_narrow() {
    assert!(prompt::GPT_GUIDANCE.contains("final answer must stand alone"));
    assert!(prompt::GPT_GUIDANCE.contains("steering that task"));
    assert!(!prompt::GPT_GUIDANCE.contains("git reset"));
    assert!(prompt::CLAUDE_GUIDANCE.contains("comment density"));
    assert!(!prompt::CLAUDE_GUIDANCE.contains("git reset"));
    assert!(!prompt::CLAUDE_GUIDANCE.contains("final answer must stand alone"));
}

fn names(tools: &[&str]) -> Vec<String> {
    tools.iter().map(|tool| (*tool).to_string()).collect()
}

#[test]
fn delegation_lists_every_specialist_with_its_description() {
    let text = prompt::delegation(specialists());
    assert!(text.starts_with("Delegate a bounded task to one fixed specialist agent."));
    assert!(text.contains("It sees only the task text"));
    for agent in specialists() {
        assert!(text.contains(&format!("\n- {}: {}", agent.name, agent.description)));
    }
    assert!(!text.contains(PRIMARY.name));
}
