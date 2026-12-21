import { useState } from "react";
import { Button } from "../../../../components/universal/button/index.js";
import { SingleDropdown } from "../../../../components/universal/dropdown/index.js";
import { setDefaultModel, useDefaultModel } from "../../desktopPreview.js";
import { SettingRow } from "../components/SettingRow.jsx";
import { providerCatalog } from "../data/catalog.js";

const models = Object.entries(providerCatalog).flatMap(([providerId, provider]) =>
  provider.models.map((id) => ({ id, providerId })),
);
const projectLimits = new Map();

export function DefaultsPanel({ onSave, credentials, onConfigure, projectId, projectName }) {
  const model = useDefaultModel();
  const { providerId } = models.find((item) => item.id === model);
  const options = models.map(({ id, providerId }) => ({
    value: id,
    label: credentials[providerId].mask ? (
      id
    ) : (
      <>
        {id} <small>API key needed</small>
      </>
    ),
  }));
  const [savedLimit, setSavedLimit] = useState(() => projectLimits.get(projectId) ?? 64);
  const [limit, setLimit] = useState(String(savedLimit));
  const value = Number(limit);
  const valid = Number.isInteger(value) && value >= 1 && value <= 256;
  const saveLimit = () => {
    projectLimits.set(projectId, value);
    setSavedLimit(value);
    onSave("Project tool-call limit saved.");
  };

  return (
    <div className="settings-panel-content">
      <div className="settings-panel-heading">
        <h2>Defaults</h2>
        <p>Configure model and turn defaults.</p>
      </div>
      <div className="settings-panel-section">
        <span className="settings-section-label">Default model</span>
        <SettingRow label="Model" hint="Applies to new sessions. Changes save automatically.">
          <SingleDropdown
            options={options}
            value={model}
            onChange={(next) => {
              setDefaultModel(next);
              onSave("Default model saved.");
            }}
            ariaLabel="Default model"
            className="settings-dropdown settings-default-model"
          />
        </SettingRow>
        {!credentials[providerId].mask && (
          <div className="settings-provider-unconfigured" role="status">
            <div>
              <strong>{providerCatalog[providerId].label} needs an API key</strong>
              <span>Add a key or select a configured model to send messages.</span>
            </div>
            <Button size="sm" onClick={() => onConfigure(providerId)}>
              Configure API key
            </Button>
          </div>
        )}
      </div>
      <div className="settings-divider" />
      <div className="settings-panel-section">
        <span className="settings-section-label">Turn execution</span>
        <SettingRow
          label="Tool-call limit"
          hint="Maximum number of tool calls allowed in one turn."
        >
          <input
            className="field settings-number"
            type="number"
            min="1"
            max="256"
            value={limit}
            onChange={(event) => {
              setLimit(event.target.value);
              onSave("");
            }}
            disabled={!projectId}
            aria-invalid={!valid}
            aria-label="Tool-call limit"
          />
        </SettingRow>
        <div className="settings-actions">
          <Button
            variant="primary"
            size="sm"
            disabled={!projectId || !valid || value === savedLimit}
            onClick={saveLimit}
          >
            Save project limit
          </Button>
          <span className="settings-save-status" role="status">
            {!projectId
              ? "Open a project to configure this setting."
              : valid
                ? `Project: ${projectName}`
                : "Enter a whole number from 1 to 256."}
          </span>
        </div>
      </div>
    </div>
  );
}
