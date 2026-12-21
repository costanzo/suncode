pub use suncode_common::tool::Risk;
#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum Decision {
    Allow,
    ApprovalRequired,
    Deny,
}

pub fn evaluate(risk: Option<Risk>, non_interactive: bool, full_control: bool) -> Decision {
    match risk {
        None => Decision::Deny,
        Some(Risk::ReadOnly) => Decision::Allow,
        Some(Risk::BrowserAccess | Risk::ComputerObserve | Risk::ComputerInput)
            if non_interactive =>
        {
            Decision::Deny
        }
        Some(Risk::ComputerObserve) => Decision::Allow,
        Some(Risk::BrowserAccess | Risk::ComputerInput) => Decision::ApprovalRequired,
        Some(_) if full_control => Decision::Allow,
        Some(_) if non_interactive => Decision::Deny,
        Some(_) => Decision::ApprovalRequired,
    }
}

/// Risk of tools the core runs itself: MCP and turn-level tools. Tool
/// providers classify their own tools.
pub fn tool_risk(name: &str) -> Option<Risk> {
    if name.starts_with("mcp__") {
        return Some(Risk::ExternalTool);
    }
    match name {
        "lsp_diagnostics" | "lsp_definition" | "lsp_references" | "lsp_hover" | "lsp_symbols"
        | "question" | "skill" | "todowrite" => Some(Risk::ReadOnly),
        _ => None,
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn defaults_match_contract() {
        assert_eq!(
            evaluate(Some(Risk::ReadOnly), false, false),
            Decision::Allow
        );
        assert_eq!(evaluate(tool_risk("skill"), false, false), Decision::Allow);
        for risk in [
            Risk::ProjectWrite,
            Risk::ProcessExecution,
            Risk::NetworkAccess,
        ] {
            assert_eq!(
                evaluate(Some(risk), false, false),
                Decision::ApprovalRequired
            );
            assert_eq!(evaluate(Some(risk), true, false), Decision::Deny);
        }
        assert_eq!(evaluate(tool_risk("unknown"), false, false), Decision::Deny);
        assert_eq!(
            evaluate(tool_risk("mcp__github__search"), false, false),
            Decision::ApprovalRequired
        );
        assert_eq!(
            evaluate(tool_risk("mcp__github__search"), true, false),
            Decision::Deny
        );
        assert_eq!(
            evaluate(Some(Risk::BrowserAccess), false, false),
            Decision::ApprovalRequired
        );
        assert_eq!(
            evaluate(Some(Risk::BrowserAccess), true, false),
            Decision::Deny
        );
    }

    #[test]
    fn browser_and_computer_require_an_interactive_host_even_under_full_control() {
        for full_control in [false, true] {
            for risk in [Risk::BrowserAccess, Risk::ComputerInput] {
                assert_eq!(
                    evaluate(Some(risk), false, full_control),
                    Decision::ApprovalRequired
                );
                assert_eq!(evaluate(Some(risk), true, full_control), Decision::Deny);
            }
            assert_eq!(
                evaluate(Some(Risk::ComputerObserve), false, full_control),
                Decision::Allow
            );
            assert_eq!(
                evaluate(Some(Risk::ComputerObserve), true, full_control),
                Decision::Deny
            );
        }
    }

    #[test]
    fn full_control_allows_project_process_and_network_but_not_unknown_tools() {
        for risk in [
            Risk::ProjectWrite,
            Risk::ProcessExecution,
            Risk::NetworkAccess,
        ] {
            assert_eq!(evaluate(Some(risk), false, true), Decision::Allow);
        }
        assert_eq!(evaluate(tool_risk("unknown"), false, true), Decision::Deny);
    }
}
