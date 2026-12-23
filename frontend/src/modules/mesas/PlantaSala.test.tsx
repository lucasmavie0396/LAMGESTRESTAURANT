import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest'
import '@testing-library/jest-dom/vitest'
import { cleanup, fireEvent, screen, within } from '@testing-library/react'
import { PlantaSala } from './PlantaSala'
import { GrelhaMesas } from '../pos/Dialogos'
import { PlantaReservas } from '../reservas/PlantaReservas'
import { AvisosProvider } from '../../contexts/AvisosContext'
import { desenhar, servidorFalso, type PedidoRecebido } from '../../testes/servidorFalso'
import { localParaUtc } from '../../utils/datas'
import { reservaNaHora } from '../../utils/planta'
import type { Mesa, PlantaZona, Reserva, Zona } from '../../types/api'

vi.mock('../../contexts/SessaoContext', () => ({ useSessao: () => ({ utilizador: { id: 1 }, tem: () => true }) }))

const zonas = [{ id: 1, nome: 'Salão', ordem: 1, activo: true, numeroMesas: 3, plantaColunas: 10, plantaLinhas: 8, plantaVersao: 4 }] as Zona[]
const planta = (extra: Partial<PlantaZona> = {}): PlantaZona[] => [{ zonaId: 1, colunas: 10, linhas: 8, versao: 4, fundoUrl: null, elementos: [], ...extra }]
const mesa = (id: number, nome: string, extra: Partial<Mesa> = {}) =>
  ({ id, nome, zonaId: 1, zonaNome: 'Salão', capacidade: 4, estado: 'Livre', activo: true, totalAberto: 0, plantaLargura: 2, plantaAltura: 2, ...extra }) as Mesa

describe('planta da sala', () => {
  beforeEach(() => {
    // O jsdom não tem PointerEvent: com o MouseEvent, os eventos de ponteiro levam as coordenadas.
    if (!('PointerEvent' in window)) vi.stubGlobal('PointerEvent', MouseEvent)
  })
  afterEach(() => {
    cleanup()
    vi.unstubAllGlobals()
    window.localStorage.clear()
  })

  it('põe a mesa no primeiro lugar livre, move com as setas, avisa sobreposições e grava a versão lida', async () => {
    const { pedidos } = servidorFalso({ 'GET /api/zonas/plantas': planta(), 'PUT /api/zonas/1/planta': { id: 1 } })
    const mesas = [mesa(1, 'M1', { plantaX: 0, plantaY: 0 }), mesa(2, 'M2'), mesa(3, 'M3', { plantaX: 5, plantaY: 5 })]
    const aoGuardar = vi.fn(async () => undefined)
    desenhar(<AvisosProvider><PlantaSala zonas={zonas} mesas={mesas} aoFechar={() => undefined} aoGuardar={aoGuardar} /></AvisosProvider>)
    expect(await screen.findByRole('button', { name: 'Gravar planta' })).toBeDisabled()
    const ficha = screen.getByRole('dialog')

    // M2 por desenhar: vai para o primeiro lugar livre (ao lado da M1).
    fireEvent.click(within(ficha).getByRole('button', { name: 'Pôr a mesa M2 na planta' }))
    expect(within(ficha).getByText('Todas as mesas desta zona estão na planta.')).toBeInTheDocument()
    const m2 = within(ficha).getByRole('button', { name: 'Mesa M2' })
    expect(m2.style.left).toBe('20%')

    // Setas: em cima da M1 bloqueia a gravação; de volta, grava.
    fireEvent.keyDown(m2, { key: 'ArrowLeft' })
    expect(within(ficha).getByText('Há mesas sobrepostas ou elementos por cima de mesas (a vermelho): afaste-os antes de gravar.')).toBeInTheDocument()
    expect(within(ficha).getByRole('button', { name: 'Gravar planta' })).toBeDisabled()
    fireEvent.keyDown(m2, { key: 'ArrowRight' })
    fireEvent.keyDown(m2, { key: 'ArrowDown' })

    fireEvent.change(within(ficha).getByLabelText('Largura'), { target: { value: '3' } })
    fireEvent.click(within(ficha).getByLabelText('Mesa redonda'))
    await vi.waitFor(() => expect(within(ficha).getByRole('button', { name: 'Gravar planta' })).toBeEnabled())
    fireEvent.click(within(ficha).getByRole('button', { name: 'Gravar planta' }))
    await vi.waitFor(() => expect(aoGuardar).toHaveBeenCalledTimes(1))
    expect(pedidos.find((p) => p.metodo === 'PUT')!.corpo).toEqual({
      versao: 4, colunas: 10, linhas: 8, fundoUrl: null, elementos: [],
      mesas: [
        { mesaId: 1, x: 0, y: 0, largura: 2, altura: 2, redonda: false },
        { mesaId: 2, x: 2, y: 1, largura: 3, altura: 2, redonda: true },
        { mesaId: 3, x: 5, y: 5, largura: 2, altura: 2, redonda: false },
      ],
    })
  })

  it('reduzir a planta deixa mesas de fora e bloqueia; retirar da planta devolve a mesa à lista', async () => {
    servidorFalso({ 'GET /api/zonas/plantas': planta() })
    desenhar(<AvisosProvider><PlantaSala zonas={zonas} mesas={[mesa(1, 'M1', { plantaX: 0, plantaY: 0 }), mesa(3, 'M3', { plantaX: 7, plantaY: 5 })]}
      aoFechar={() => undefined} aoGuardar={async () => undefined} /></AvisosProvider>)
    fireEvent.change(await screen.findByLabelText('Largura (casas)'), { target: { value: '8' } })
    const ficha = screen.getByRole('dialog')
    expect(within(ficha).getByText('Há mesas ou elementos fora da planta (a vermelho): mova-os ou aumente a planta.')).toBeInTheDocument()
    fireEvent.click(within(ficha).getByRole('button', { name: 'Mesa M3' }))
    fireEvent.click(within(ficha).getByRole('button', { name: 'Retirar da planta' }))
    expect(within(ficha).getByRole('button', { name: 'Pôr a mesa M3 na planta' })).toBeInTheDocument()
    await vi.waitFor(() => expect(within(ficha).getByRole('button', { name: 'Gravar planta' })).toBeEnabled())
  })

  it('elementos: acrescenta, não deixa tapar mesas, roda, apaga; retira a foto de fundo e grava tudo', async () => {
    const { pedidos } = servidorFalso({
      'GET /api/zonas/plantas': planta({ fundoUrl: '/api/imagens/abc', elementos: [{ id: 7, tipo: 'Parede', x: 0, y: 7, largura: 10, altura: 1, texto: null }] }),
      'PUT /api/zonas/1/planta': { id: 1 },
    })
    const aoGuardar = vi.fn(async () => undefined)
    desenhar(<AvisosProvider><PlantaSala zonas={zonas} mesas={[mesa(1, 'M1', { plantaX: 0, plantaY: 0 })]} aoFechar={() => undefined} aoGuardar={aoGuardar} /></AvisosProvider>)
    expect(await screen.findByRole('button', { name: 'Elemento Parede' })).toBeInTheDocument()
    const ficha = screen.getByRole('dialog')
    expect(ficha.querySelector('img[src="/api/imagens/abc"]')).not.toBeNull()

    // Balcão (4 × 1) no primeiro lugar livre, ao lado da M1; com texto.
    fireEvent.click(within(ficha).getByRole('button', { name: 'Balcão' }))
    const balcao = within(ficha).getByRole('button', { name: 'Elemento Balcão' })
    expect(balcao.style.left).toBe('20%')
    fireEvent.change(within(ficha).getByLabelText('Texto (opcional)'), { target: { value: 'Bar' } })

    // Por cima da mesa: bloqueia; rodar 90° e afastar resolve.
    fireEvent.keyDown(within(ficha).getByRole('button', { name: 'Elemento Balcão Bar' }), { key: 'ArrowLeft' })
    expect(within(ficha).getByText('Há mesas sobrepostas ou elementos por cima de mesas (a vermelho): afaste-os antes de gravar.')).toBeInTheDocument()
    fireEvent.keyDown(within(ficha).getByRole('button', { name: 'Elemento Balcão Bar' }), { key: 'ArrowRight' })
    fireEvent.keyDown(within(ficha).getByRole('button', { name: 'Elemento Balcão Bar' }), { key: 'ArrowRight' })
    fireEvent.click(within(ficha).getByRole('button', { name: /Rodar 90°/ }))

    // Apagar a parede; retirar a foto.
    fireEvent.click(within(ficha).getByRole('button', { name: 'Elemento Parede' }))
    fireEvent.click(within(ficha).getByRole('button', { name: /^Apagar$/ }))
    fireEvent.click(within(ficha).getByRole('button', { name: 'Retirar foto' }))
    await vi.waitFor(() => expect(within(ficha).getByRole('button', { name: 'Gravar planta' })).toBeEnabled())
    fireEvent.click(within(ficha).getByRole('button', { name: 'Gravar planta' }))
    await vi.waitFor(() => expect(aoGuardar).toHaveBeenCalledTimes(1))
    const corpo = pedidos.find((p) => p.metodo === 'PUT')!.corpo as { fundoUrl: string | null; elementos: unknown[] }
    expect(corpo.fundoUrl).toBeNull()
    expect(corpo.elementos).toEqual([{ tipo: 'Balcao', x: 3, y: 0, largura: 1, altura: 4, texto: 'Bar' }])
  })

  it('no POS, a lista continua por omissão; «Planta» mostra as mesas desenhadas, os elementos e as outras mesas por baixo', async () => {
    servidorFalso({ 'GET /api/zonas/plantas': planta({ elementos: [{ id: 1, tipo: 'Balcao', x: 4, y: 0, largura: 4, altura: 1, texto: 'Bar' }] }) })
    const escolher = vi.fn()
    const mesas = [mesa(1, 'M1', { plantaX: 0, plantaY: 0, zonaColunas: 10, zonaLinhas: 8, plantaRedonda: true }), mesa(2, 'M2', { estado: 'Ocupada', totalAberto: 150 })]
    desenhar(<AvisosProvider><GrelhaMesas mesas={mesas} aoEscolher={escolher} /></AvisosProvider>)
    expect(screen.getByRole('button', { name: 'Lista' })).toHaveAttribute('aria-pressed', 'true')
    expect(screen.queryByRole('group', { name: 'Planta de Salão' })).not.toBeInTheDocument()

    fireEvent.click(screen.getByRole('button', { name: 'Planta' }))
    const vista = screen.getByRole('group', { name: 'Planta de Salão' })
    expect(within(vista).getByRole('button', { name: 'Mesa M1' }).className).toContain('rounded-full')
    expect(await within(vista).findByText('Bar')).toBeInTheDocument()
    expect(within(vista).queryByText('M2')).not.toBeInTheDocument()
    fireEvent.click(screen.getByText('M2'))
    expect(escolher).toHaveBeenCalledWith(mesas[1])
    expect(window.localStorage.getItem('lamgest.vista-mesas')).toBe('planta')
  })

  it('sem nenhuma mesa desenhada, o POS não mostra a escolha Lista | Planta', () => {
    servidorFalso({})
    desenhar(<AvisosProvider><GrelhaMesas mesas={[mesa(1, 'M1')]} aoEscolher={() => undefined} /></AvisosProvider>)
    expect(screen.queryByRole('button', { name: 'Planta' })).not.toBeInTheDocument()
  })

  it('no POS, arrastar uma mesa ocupada para outra ocupada junta as contas (com as versões lidas)', async () => {
    window.localStorage.setItem('lamgest.vista-mesas', 'planta')
    const { pedidos } = servidorFalso({
      'GET /api/zonas/plantas': planta(),
      'GET /api/pedidos': (p: PedidoRecebido) => ({ itens: p.url.includes('mesaId=1')
        ? [{ id: 11, numero: 'P-11', contaMesa: 1, total: 40, rowVersion: 'CCC=' }, { id: 10, numero: 'P-10', contaMesa: 0, total: 60, rowVersion: 'AAA=' }]
        : [{ id: 20, numero: 'P-20', contaMesa: 0, total: 50, rowVersion: 'BBB=' }], total: 1, numeroPagina: 1, tamanhoPagina: 1 }),
      'POST /api/pedidos/mover-mesa': { id: 20 },
    })
    const escolher = vi.fn()
    const mesas = [
      mesa(1, 'M1', { plantaX: 0, plantaY: 0, estado: 'Ocupada', totalAberto: 100 }),
      mesa(2, 'M2', { plantaX: 4, plantaY: 0, estado: 'Ocupada', totalAberto: 50 }),
    ]
    desenhar(<AvisosProvider><GrelhaMesas mesas={mesas} aoEscolher={escolher} arrastarContas /></AvisosProvider>)
    const vista = screen.getByRole('group', { name: 'Planta de Salão' })
    const [origem, destino] = ['1', '2'].map((id) => vista.querySelector<HTMLElement>(`[data-mesa-id="${id}"]`)!)
    vi.stubGlobal('document', Object.assign(document, { elementsFromPoint: () => [origem, destino] }))

    fireEvent.pointerDown(origem, { clientX: 10, clientY: 10 })
    fireEvent.pointerMove(vista, { clientX: 120, clientY: 10 })
    fireEvent.pointerUp(vista, { clientX: 120, clientY: 10 })
    const dialogo = await screen.findByRole('dialog', { name: 'Juntar contas' })
    expect(escolher).not.toHaveBeenCalled()
    fireEvent.change(within(dialogo).getByLabelText('Motivo (opcional)'), { target: { value: 'Mesmo grupo' } })
    // Uma só conta na outra mesa: já vem escolhida; a alternativa é manter as contas separadas.
    expect(await within(dialogo).findByRole('button', { name: /Juntar: Conta da mesa/ })).toHaveAttribute('aria-pressed', 'true')
    expect(within(dialogo).getByRole('button', { name: /Manter as contas separadas/ })).toBeInTheDocument()
    fireEvent.click(within(dialogo).getByRole('button', { name: 'Juntar' }))
    await vi.waitFor(() => expect(screen.queryByRole('dialog')).not.toBeInTheDocument())
    expect(pedidos.find((p) => p.metodo === 'POST')!.corpo).toEqual({
      mesaOrigemId: 1, mesaDestinoId: 2, contas: [{ pedidoId: 10, rowVersion: 'AAA=' }, { pedidoId: 11, rowVersion: 'CCC=' }],
      pedidoDestinoId: 20, rowVersionDestino: 'BBB=', motivo: 'Mesmo grupo',
    })
  })

  it('reservas: a planta mostra as mesas reservadas à hora escolhida e reserva as livres', async () => {
    servidorFalso({})
    const reservas = [
      { id: 1, mesaId: 1, nomeCliente: 'Ana', inicioUtc: localParaUtc('2026-12-24', '19:00'), duracaoMinutos: 120, estado: 'Confirmada' },
      { id: 2, mesaId: 2, nomeCliente: 'Rui', inicioUtc: localParaUtc('2026-12-24', '19:00'), duracaoMinutos: 120, estado: 'Cancelada' },
    ] as Reserva[]
    expect(reservaNaHora(reservas, 1, new Date(localParaUtc('2026-12-24', '20:59')).getTime())?.nomeCliente).toBe('Ana')
    expect(reservaNaHora(reservas, 1, new Date(localParaUtc('2026-12-24', '21:00')).getTime())).toBeUndefined()
    // Uma zona ocupa só as suas mesas; o estabelecimento ocupa todas.
    const as22 = new Date(localParaUtc('2026-12-24', '22:00')).getTime()
    const maior = (ambito: 'Zona' | 'Estabelecimento') => [{ ...reservas[0], id: 3, mesaId: null, ambito, zonaId: ambito === 'Zona' ? 1 : null, nomeCliente: 'Festa', inicioUtc: localParaUtc('2026-12-24', '21:30') }] as Reserva[]
    expect(reservaNaHora(maior('Zona'), 2, as22, 1)?.nomeCliente).toBe('Festa')
    expect(reservaNaHora(maior('Zona'), 2, as22, 7)).toBeUndefined()
    expect(reservaNaHora(maior('Estabelecimento'), 2, as22, 7)?.nomeCliente).toBe('Festa')

    const aoReservar = vi.fn()
    const mesas = [mesa(1, 'M1', { plantaX: 0, plantaY: 0 }), mesa(2, 'M2', { plantaX: 4, plantaY: 0 })]
    desenhar(<PlantaReservas dia="2026-12-24" mesas={mesas} plantas={planta()} reservas={reservas} aoReservar={aoReservar} />)
    expect(screen.getByRole('img', { name: /Mesa M1 reservada por Ana/ })).toBeInTheDocument()
    fireEvent.click(screen.getByRole('button', { name: 'Reservar a mesa M2 às 19:00' }))
    expect(aoReservar).toHaveBeenCalledWith(mesas[1], '19:00')

    fireEvent.change(screen.getByLabelText('Mesas reservadas às'), { target: { value: '22:00' } })
    expect(screen.getByRole('button', { name: 'Reservar a mesa M1 às 22:00' })).toBeInTheDocument()
  })
  it('com várias zonas, o POS mostra primeiro as zonas; escolhida uma, só as mesas dela, com «Zonas» para voltar', () => {
    servidorFalso({})
    const escolher = vi.fn()
    const mesas = [mesa(1, 'S1'), mesa(2, 'S2', { estado: 'Ocupada', totalAberto: 80 }), mesa(3, 'E1', { zonaId: 2, zonaNome: 'Esplanada' })]
    desenhar(<AvisosProvider><GrelhaMesas mesas={mesas} aoEscolher={escolher} /></AvisosProvider>)
    expect(screen.queryByText('S1')).not.toBeInTheDocument()
    const salao = screen.getByRole('listitem', { name: 'Zona Salão' })
    expect(salao).toHaveTextContent('2 mesas')
    expect(salao).toHaveTextContent('1 livres')
    expect(salao).toHaveTextContent('1 ocupadas')

    fireEvent.click(screen.getByRole('listitem', { name: 'Zona Esplanada' }))
    expect(screen.getByText('E1')).toBeInTheDocument()
    expect(screen.queryByText('S1')).not.toBeInTheDocument()
    fireEvent.click(screen.getByRole('button', { name: 'Salão' }))
    fireEvent.click(screen.getByText('S1'))
    expect(escolher).toHaveBeenCalledWith(mesas[0])
    fireEvent.click(screen.getByRole('button', { name: 'Zonas' }))
    expect(screen.getByRole('list', { name: 'Zonas' })).toBeInTheDocument()
  })

  it('«Apagar planta» deixa todas as mesas por desenhar, sem elementos nem fundo, e só fica apagada ao gravar', async () => {
    const { pedidos } = servidorFalso({
      'GET /api/zonas/plantas': planta({ colunas: 30, fundoUrl: '/api/imagens/abc', elementos: [{ id: 7, tipo: 'Parede', x: 0, y: 7, largura: 10, altura: 1, texto: null }] }),
      'PUT /api/zonas/1/planta': { id: 1 },
    })
    vi.stubGlobal('confirm', () => true)
    const aoGuardar = vi.fn(async () => undefined)
    desenhar(<AvisosProvider><PlantaSala zonas={zonas} mesas={[mesa(1, 'M1', { plantaX: 0, plantaY: 0 })]} aoFechar={() => undefined} aoGuardar={aoGuardar} /></AvisosProvider>)
    fireEvent.click(await screen.findByRole('button', { name: /Apagar planta/ }))
    const ficha = screen.getByRole('dialog')
    expect(within(ficha).getByRole('button', { name: 'Pôr a mesa M1 na planta' })).toBeInTheDocument()
    expect(within(ficha).queryByRole('button', { name: 'Elemento Parede' })).not.toBeInTheDocument()
    expect(within(ficha).getByRole('button', { name: /Apagar planta/ })).toBeDisabled()
    expect(pedidos.some((p) => p.metodo === 'PUT')).toBe(false)

    await vi.waitFor(() => expect(within(ficha).getByRole('button', { name: 'Gravar planta' })).toBeEnabled())
    fireEvent.click(within(ficha).getByRole('button', { name: 'Gravar planta' }))
    await vi.waitFor(() => expect(aoGuardar).toHaveBeenCalledTimes(1))
    expect(pedidos.find((p) => p.metodo === 'PUT')!.corpo).toEqual({
      versao: 4, colunas: 24, linhas: 16, fundoUrl: null, elementos: [],
      mesas: [{ mesaId: 1, x: null, y: null, largura: 2, altura: 2, redonda: false }],
    })
  })
})
