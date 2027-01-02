import { dataCurta } from '../../utils/datas'

/** Datas AAAA-MM-DD escolhidas no filtro; vazias = sem limite. */
export interface Datas { desde: string; ate: string }
export const SEM_DATAS: Datas = { desde: '', ate: '' }

/** Texto do filtro na lista exportada. */
export const textoDatas = ({ desde, ate }: Datas) =>
  desde && ate ? `De ${dataCurta(desde)} a ${dataCurta(ate)}` : desde ? `Desde ${dataCurta(desde)}` : ate ? `Até ${dataCurta(ate)}` : null

/** Nome do ficheiro exportado, com as datas escolhidas. */
export const nomeComDatas = (nome: string, { desde, ate }: Datas) => [nome, desde && `de-${desde}`, ate && `ate-${ate}`].filter(Boolean).join('_')
