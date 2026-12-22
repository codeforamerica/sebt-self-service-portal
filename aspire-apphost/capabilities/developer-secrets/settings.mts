// Turns routed Doppler secrets into Aspire secret parameters, so the dashboard masks the values.

import type { DistributedApplicationBuilder } from "../../.aspire/modules/aspire.mjs";
import type { ConfigSetting } from "../requirements.mjs";
import type { RoutedSecret, RoutedSecrets } from "./routing.mjs";

export interface DeveloperSecretSettings {
  api: ConfigSetting[];
  web: ConfigSetting[];
}

async function toSettings(
  builder: DistributedApplicationBuilder,
  secrets: readonly RoutedSecret[],
): Promise<ConfigSetting[]> {
  const settings: ConfigSetting[] = [];
  for (const secret of secrets) {
    const parameter = await builder.addParameter(secret.parameterName, {
      value: secret.value,
      secret: true,
    });
    settings.push({ key: secret.appKey, value: parameter, why: secret.why });
  }
  return settings;
}

/** The settings of one state's secrets, from the parameters the graph made once. */
export function settingsForState(
  settings: DeveloperSecretSettings,
  stateSecrets: RoutedSecrets,
): DeveloperSecretSettings {
  const keys = new Set([...stateSecrets.api, ...stateSecrets.web].map((secret) => secret.appKey));
  const keep = (setting: ConfigSetting): boolean => keys.has(setting.key);
  return { api: settings.api.filter(keep), web: settings.web.filter(keep) };
}

export async function developerSecretSettings(
  builder: DistributedApplicationBuilder,
  routed: RoutedSecrets,
): Promise<DeveloperSecretSettings> {
  return {
    api: await toSettings(builder, routed.api),
    web: await toSettings(builder, routed.web),
  };
}
