import { isValidElement } from 'react';
import { renderToStaticMarkup } from 'react-dom/server';
import { describe, expect, it, vi } from 'vitest';
import { ptBR } from '../i18n/pt-BR';
import { ErrorBoundary, ErrorScreen, SimulatedFailure } from './ErrorBoundary';

// PKG-3 (web part): a render failure shows the pt-BR "Erro inesperado" screen and tells the core.
describe('ErrorBoundary', () => {
  it('shows the pt-BR error screen from States.dc.html', () => {
    const html = renderToStaticMarkup(<ErrorScreen details="TypeError: x" onReload={() => undefined} />);

    expect(html).toContain('Algo deu errado na interface');
    expect(html).toContain(ptBR.uiErrorText);
    expect(html).toContain('Recarregar a interface');
    expect(html).toContain('Copiar detalhes');
    expect(html).toContain('<summary>Detalhes técnicos</summary>');
    expect(html).toContain('role="alert"');
    expect(html).toContain('TypeError: x');
  });

  it('keeps the error type, message and stack for the details', () => {
    const state = ErrorBoundary.getDerivedStateFromError(new TypeError('boom'));

    expect(state.details).toMatch(/^TypeError: boom\n/);
    expect(ErrorBoundary.getDerivedStateFromError('text').details).toBe('text\n');
  });

  it('tells the core once per failure and adds the component stack', () => {
    const onError = vi.fn();
    const boundary = new ErrorBoundary({ children: null, onError });
    const updates: ((state: { details: string | undefined }) => { details: string })[] = [];
    boundary.setState = ((update: (typeof updates)[number]) => updates.push(update)) as typeof boundary.setState;

    boundary.componentDidCatch(new Error('boom'), { componentStack: '\n    at Editor' });

    expect(onError).toHaveBeenCalledTimes(1);
    expect(updates[0]!({ details: 'Error: boom\n' }).details).toBe('Error: boom\n\n    at Editor');
  });

  it('renders the children until something fails, then the error screen', () => {
    const boundary = new ErrorBoundary({ children: 'conteúdo', onError: () => undefined, onReload: () => undefined });
    expect(boundary.render()).toBe('conteúdo');

    boundary.state = { details: 'Error: x\n' };
    const screen = boundary.render();
    expect(isValidElement(screen) && screen.type === ErrorScreen).toBe(true);
  });

  it('the simulated failure throws while rendering', () => {
    expect(() => SimulatedFailure()).toThrow('simulated_ui_error');
  });
});
