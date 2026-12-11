import { api } from '../api/cliente'
import type { PlantaZona } from '../types/api'
import { useDados } from './useDados'

/** Plantas das zonas (fundo e elementos) para a vista «Planta»; só pede ao servidor quando a vista está activa. */
export function usePlantas(activo: boolean): PlantaZona[] | null {
  const plantas = useDados(() => (activo ? api.get<PlantaZona[]>('/api/zonas/plantas') : Promise.resolve(null)), [activo])
  return plantas.dados
}
