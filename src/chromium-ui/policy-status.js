(() => {
  "use strict";

  const data = window.iwebitPolicyStatus || {};
  const text = (selector, value) => {
    const element = document.querySelector(selector);
    if (element) element.textContent = value == null || value === "" ? "—" : String(value);
  };

  const states = {
    active: ["Política ativa", "A política local está a ser aplicada.", "active"],
    expired: ["Política expirada", "A política requer sincronização antes de permitir navegação.", "warning"],
    invalid: ["Política inválida", "A política foi rejeitada por razões de segurança.", "error"],
    unavailable: ["Política indisponível", "Não existe uma política válida disponível neste dispositivo.", "error"]
  };

  const state = Object.prototype.hasOwnProperty.call(states, data.policyState)
    ? data.policyState
    : "unavailable";
  const [title, message, indicatorClass] = states[state];

  text("[data-policy-state]", title);
  text("[data-policy-message]", message);
  text("[data-policy-version]", data.policyVersion);
  text("[data-last-sync]", data.lastSyncAt);
  text("[data-next-sync]", data.nextSyncAt);
  text("[data-connection]", data.connectionState);
  text("[data-blocklist-count]", data.blocklistCount);
  text("[data-allowlist-count]", data.allowlistCount);
  text("[data-extensions-managed]", data.extensionsManaged ? "Sim" : "Não");

  const indicator = document.querySelector("[data-status-indicator]");
  if (indicator) indicator.classList.add(indicatorClass);
})();
