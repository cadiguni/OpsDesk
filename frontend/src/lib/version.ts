/**
 * Versão do SPA, embutida no build pelo `define` do vite.config.ts.
 *
 * A do backend é a mesma no mesmo release, e responde em `GET /api/version`. As duas podem
 * divergir por alguns minutos durante um deploy, e é para enxergar isso que o commit vem
 * junto quando a imagem foi construída com ele.
 */
declare const __APP_VERSION__: string
declare const __APP_REVISION__: string

export const appVersion: string = __APP_VERSION__

/** Os sete primeiros caracteres do commit, ou vazio fora de uma imagem construída pela pipeline. */
export const appRevision: string = __APP_REVISION__

/** "v2.1.0" ou "v2.1.0 (abc1234)". */
export function versionLabel(version = appVersion, revision = appRevision): string {
  return revision ? `v${version} (${revision})` : `v${version}`
}
