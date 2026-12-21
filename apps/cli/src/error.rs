use suncode_sdk::BusinessError;

#[derive(Debug, Clone, PartialEq, Eq)]
pub struct CliError {
    pub code: String,
    pub message: String,
    pub exit_code: u8,
}

impl CliError {
    pub fn invalid(message: impl Into<String>) -> Self {
        Self {
            code: "invalid_arguments".into(),
            message: message.into(),
            exit_code: 2,
        }
    }

    pub fn io(message: impl Into<String>) -> Self {
        Self {
            code: "io_error".into(),
            message: message.into(),
            exit_code: 1,
        }
    }

    pub fn internal(message: impl Into<String>) -> Self {
        Self {
            code: "internal_error".into(),
            message: message.into(),
            exit_code: 1,
        }
    }

    pub fn interrupted() -> Self {
        Self {
            code: "interrupted".into(),
            message: "operation interrupted by user".into(),
            exit_code: 130,
        }
    }

    pub fn from_business(mut error: BusinessError) -> Self {
        let exit_code = match error.code.as_str() {
            "invalid_arguments" | "serialization_error" => 2,
            "model_unavailable"
            | "credential_unavailable"
            | "credential_missing"
            | "credential_locked"
            | "credential_access_denied"
            | "credential_store_unavailable"
            | "provider_not_found" => 3,
            "approval_required"
            | "question_required"
            | "authorization_denied"
            | "policy_denied" => 4,
            "agent_already_active" => {
                error.message.push_str(
                    ". Close the other SunCode host or set SUNCODE_DATA_DIRECTORY to a different directory.",
                );
                5
            }
            _ => 1,
        };
        Self {
            code: error.code,
            message: error.message,
            exit_code,
        }
    }
}

impl From<std::io::Error> for CliError {
    fn from(error: std::io::Error) -> Self {
        Self::io(error.to_string())
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn maps_stable_exit_statuses() {
        assert_eq!(
            CliError::from_business(BusinessError::new("agent_already_active", "busy")).exit_code,
            5
        );
        assert_eq!(
            CliError::from_business(BusinessError::new("model_unavailable", "missing")).exit_code,
            3
        );
        assert_eq!(
            CliError::from_business(BusinessError::new("database_error", "failed")).exit_code,
            1
        );
    }
}
