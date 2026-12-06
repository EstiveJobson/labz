import type { ComponentView, DocumentView, ResultRow, UsageView, WireView } from '../../../schemas/generated/bridge.v1';
import { useEditor, useEditorContext } from '../editor/context';
import type { EditorActions } from '../editor/actions';
import { ptBR } from '../i18n/pt-BR';
import { Field } from './Field';
import { RatingBadge } from './ResultsPanel';

/** The selected component's values, results and actions; with nothing selected, the project settings. */
export function PropertiesPanel() {
  const { actions } = useEditorContext();
  const selection = useEditor((state) => state.selection);
  const component = useEditor((state) => (selection?.kind === 'component' ? state.components.get(selection.id) : undefined));
  const wire = useEditor((state) => (selection?.kind === 'wire' ? state.wires.get(selection.id) : undefined));
  const row = useEditor((state) => (component ? state.solve?.components.find((item) => item.componentId === component.id) : undefined));
  const usage = useEditor((state) => state.usage);
  const document = useEditor((state) => state.document);

  return <PropertiesView actions={actions} component={component} wire={wire} row={row} usage={usage} document={document} />;
}

export function PropertiesView({
  actions,
  component,
  wire,
  row,
  usage,
  document,
}: {
  actions: Pick<EditorActions, 'setParam' | 'setUsage' | 'setAutosaveInterval' | 'rotate' | 'remove' | 'removeWire'>;
  component: ComponentView | undefined;
  wire: WireView | undefined;
  row: ResultRow | undefined;
  usage: UsageView | undefined;
  document: DocumentView | undefined;
}) {
  if (component) {
    return (
      <aside className="properties" aria-label={ptBR.properties}>
        <div>
          <p className="label">{ptBR.selected}</p>
          <h2 className="mono selected-id">{component.id}</h2>
          <p className="selected-type">{component.typeLabel}</p>
        </div>
        {component.params.length > 0 && (
          <section className="stack">
            <p className="label">{ptBR.values}</p>
            {component.params.map((param) =>
              param.kind === 'choice' ? (
                <div key={param.name} className="field">
                  {param.label}
                  <div className="segmented" role="radiogroup" aria-label={param.label}>
                    {(param.choices ?? []).map((choice) => (
                      <button
                        key={choice.value}
                        type="button"
                        role="radio"
                        aria-checked={param.display === choice.value}
                        className={param.display === choice.value ? 'segment segment-on' : 'segment'}
                        onClick={() => void actions.setParam(component.id, param.name, choice.value)}
                      >
                        {choice.label}
                      </button>
                    ))}
                  </div>
                </div>
              ) : (
                <Field
                  key={`${component.id}.${param.name}:${param.display}`}
                  label={param.label}
                  value={param.display}
                  onCommit={(text) => actions.setParam(component.id, param.name, text)}
                />
              ),
            )}
            <p className="hint">{ptBR.valueHint}</p>
          </section>
        )}
        {row && (row.voltage || row.current || row.power) && (
          <section className="result-box">
            <p className="label">{ptBR.result}</p>
            <dl className="result-grid">
              {row.voltage && (
                <>
                  <dt>{ptBR.columnVoltage}</dt>
                  <dd className="mono num">{row.voltage.display}</dd>
                </>
              )}
              {row.current && (
                <>
                  <dt>{ptBR.columnCurrent}</dt>
                  <dd className="mono num">{row.current.display}</dd>
                </>
              )}
              {row.power && (
                <>
                  <dt>{ptBR.columnPower}</dt>
                  <dd className="mono num">{row.power.display}</dd>
                </>
              )}
              {row.rating && (
                <>
                  <dt>{ptBR.usageOfRating}</dt>
                  <dd className="mono num">{row.rating.usage.display}</dd>
                </>
              )}
            </dl>
            {row.rating && <RatingBadge rating={row.rating} />}
          </section>
        )}
        <div className="actions-row">
          <button type="button" className="button" onClick={() => actions.rotate(component.id)}>
            {ptBR.rotate}
          </button>
          <button type="button" className="button button-quiet" onClick={() => actions.remove(component.id)}>
            {ptBR.remove}
          </button>
        </div>
      </aside>
    );
  }

  if (wire) {
    return (
      <aside className="properties" aria-label={ptBR.properties}>
        <div>
          <p className="label">{ptBR.selected}</p>
          <h2 className="selected-wire">{ptBR.selectedWire}</h2>
          <p className="mono selected-type">
            {wire.from.componentId}.{wire.from.pin} — {wire.to.componentId}.{wire.to.pin}
          </p>
        </div>
        <div className="actions-row">
          <button type="button" className="button button-quiet" onClick={() => actions.removeWire(wire.id)}>
            {ptBR.removeWire}
          </button>
        </div>
      </aside>
    );
  }

  return (
    <aside className="properties" aria-label={ptBR.properties}>
      <div>
        <p className="label">{ptBR.project}</p>
        <p className="hint">{ptBR.nothingSelected}</p>
      </div>
      {usage && (
        <section className="stack">
          <p className="label">{ptBR.usage}</p>
          <Field key={`load:${usage.load.display}`} label={usage.load.label} value={usage.load.display} onCommit={(text) => actions.setUsage(usage.load.target, text)} />
          {usage.panels.map((panel) => (
            <Field key={`${panel.target}:${panel.display}`} label={panel.label} value={panel.display} onCommit={(text) => actions.setUsage(panel.target, text)} />
          ))}
          <p className="hint">{ptBR.fieldHint}</p>
        </section>
      )}
      {document && (
        <section className="stack">
          <Field key={`autosave:${document.autosave}`} label={ptBR.autosave} value={document.autosave} onCommit={(text) => actions.setAutosaveInterval(text)} />
        </section>
      )}
    </aside>
  );
}
