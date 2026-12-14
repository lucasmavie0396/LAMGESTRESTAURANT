import { afterEach, describe, expect, it } from 'vitest'
import '@testing-library/jest-dom/vitest'
import { cleanup, fireEvent, render, screen } from '@testing-library/react'
import { MemoryRouter } from 'react-router-dom'
import { SinoNotificacoes, type Notificacao } from './SinoNotificacoes'

const avisos: Notificacao[] = [
  { chave: 'producao', nivel: 'aviso', texto: 'Modo de testes: as vendas e os documentos podem ser apagados antes de iniciar a produção.', ligacao: { para: '/configuracoes?aba=sistema', rotulo: 'Iniciar produção' } },
  { chave: 'copias', nivel: 'critico', texto: 'Sem cópia de segurança recente: A última cópia de segurança tem 4 dias.', ligacao: { para: '/configuracoes?aba=sistema', rotulo: 'Ver estado do servidor' } },
]

const desenhar = (n: Notificacao[]) => render(<MemoryRouter><SinoNotificacoes notificacoes={n} /></MemoryRouter>)

describe('sino de notificações', () => {
  afterEach(cleanup)

  it('mostra o número de avisos e só abre a lista ao carregar; fecha com Esc', () => {
    desenhar(avisos)
    const sino = screen.getByRole('button', { name: 'Notificações (2)' })
    expect(sino).toHaveTextContent('2')
    expect(screen.queryByText(/Modo de testes/)).not.toBeInTheDocument()

    fireEvent.click(sino)
    const lista = screen.getByRole('dialog', { name: 'Notificações' })
    expect(lista).toHaveTextContent('Sem cópia de segurança recente')
    expect(screen.getByText(/^Modo de testes: as vendas/)).toBeInTheDocument()
    expect(screen.getByRole('link', { name: 'Iniciar produção' })).toHaveAttribute('href', '/configuracoes?aba=sistema')
    expect(screen.getByRole('link', { name: 'Ver estado do servidor' })).toBeInTheDocument()

    fireEvent.keyDown(document, { key: 'Escape' })
    expect(screen.queryByRole('dialog', { name: 'Notificações' })).not.toBeInTheDocument()
  })

  it('o número fica vermelho com um aviso crítico e amarelo sem ele', () => {
    desenhar(avisos)
    expect(screen.getByText('2')).toHaveClass('bg-red-600')
    cleanup()
    desenhar([avisos[0]])
    expect(screen.getByText('1')).toHaveClass('bg-amber-400')
  })

  it('sem avisos: sem número e a lista diz que não há notificações', () => {
    desenhar([])
    fireEvent.click(screen.getByRole('button', { name: 'Notificações (nenhuma)' }))
    expect(screen.getByText('Sem notificações.')).toBeInTheDocument()
  })
})
