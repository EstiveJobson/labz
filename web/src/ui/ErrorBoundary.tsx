import { Component, useState, type ErrorInfo, type ReactNode } from 'react';
import { ptBR } from '../i18n/pt-BR';

interface Props {
  children: ReactNode;
  /** Told once per failure, so the core can log it and keep a snapshot (PKG-3). No details go along. */
  onError: () => void;
  /** Reloads the page; the core still holds the project and sends it again. */
  onReload?: () => void;
}

interface State {
  details: string | undefined;
}

/**
 * Catches a failure while the interface renders and shows the "Erro inesperado" screen from
 * docs/design/mockups/States.dc.html instead of a blank window. The details stay on this page:
 * they are shown only on request and copied only by the person.
 */
export class ErrorBoundary extends Component<Props, State> {
  override state: State = { details: undefined };

  static getDerivedStateFromError(error: unknown): State {
    return { details: describe(error) };
  }

  override componentDidCatch(_error: unknown, info: ErrorInfo): void {
    this.setState((state) => ({ details: `${state.details ?? ''}${info.componentStack ?? ''}` }));
    this.props.onError();
  }

  override render() {
    if (this.state.details === undefined) {
      return this.props.children;
    }

    return <ErrorScreen details={this.state.details} onReload={this.props.onReload ?? (() => window.location.reload())} />;
  }
}

export function ErrorScreen({ details, onReload }: { details: string; onReload: () => void }) {
  const [copied, setCopied] = useState<'no' | 'yes' | 'failed'>('no');

  const copy = () => {
    void (async () => {
      try {
        await navigator.clipboard.writeText(details);
        setCopied('yes');
      } catch {
        setCopied('failed');
      }
    })();
  };

  return (
    <div className="state-screen">
      <div className="state-bar">
        <span className="dot-wordmark">{ptBR.appTitle}</span>
      </div>
      <div className="state-body state-body-start" role="alert">
        <svg width="28" height="28" viewBox="0 0 11 11" aria-hidden="true" className="error-mark">
          <path d="M3.5 1h4L10 3.5v4L7.5 10h-4L1 7.5v-4Z" />
          <path d="M5.5 3.2v2.8M5.5 7.6v.1" />
        </svg>
        <p className="state-title">{ptBR.uiErrorTitle}</p>
        <p className="state-text">{ptBR.uiErrorText}</p>
        <div className="actions-row">
          <button type="button" className="button button-primary" onClick={onReload}>
            {ptBR.reloadUi}
          </button>
          <button type="button" className="button" onClick={copy}>
            {copied === 'yes' ? ptBR.detailsCopied : copied === 'failed' ? ptBR.copyFailed : ptBR.copyDetails}
          </button>
        </div>
        <details className="error-details">
          <summary>{ptBR.technicalDetails}</summary>
          <pre>{details}</pre>
        </details>
      </div>
    </div>
  );
}

function describe(error: unknown): string {
  if (error instanceof Error) {
    return `${error.name}: ${error.message}\n${error.stack ?? ''}\n`;
  }

  return `${String(error)}\n`;
}

/** Throws while rendering, so the Diagnóstico menu can show the error screen on purpose (PKG-3). */
export function SimulatedFailure(): never {
  throw new Error('simulated_ui_error');
}
