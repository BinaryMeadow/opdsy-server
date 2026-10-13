declare module 'eslint-plugin-jsx-a11y' {
  import type { Linter } from 'eslint';

  interface JsxA11yPlugin {
    flatConfigs: { recommended: Linter.Config; strict: Linter.Config };
  }

  const plugin: JsxA11yPlugin;
  export default plugin;
}
