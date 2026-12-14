import { useEffect, useLayoutEffect, useState } from 'react';

export const TOUR_KEY = 'cd.office.tour.v1';
const STEPS = [
  { target: null, title: 'Bem-vindo ao escritório', body: 'Cada robô é um agente com uma única estratégia e uma carteira virtual de 1.000 USDT. Aqui você vê, de relance, o que cada um está fazendo. Tudo em paper: nenhum dinheiro real é movimentado.' },
  { target: 'kpis', title: 'O resumo da mesa', body: 'Quantos agentes estão posicionados, o patrimônio virtual somado e quanto falta para a próxima decisão. Os agentes decidem uma vez por dia, no fechamento UTC.' },
  { target: 'stage', title: 'Um robô por tarefa', body: 'A cor do losango sobre cada robô (e do anel no chão) mostra a atividade: verde posicionado, cinza em caixa, azul coletando funding, vermelho marcado para corte. O balão resume a posição e o motivo.' },
  { target: 'filters', title: 'Encontre rápido', body: 'Filtre pelo que os robôs estão fazendo ou busque pelo nome. Quem fica fora do filtro aparece apagado no escritório.' },
  { target: 'views', title: 'Escolha a visão', body: 'Prefere algo mais direto? Troque para os cartões: mesmas informações, sem 3D. A escolha fica salva.' },
  { target: 'help', title: 'Sempre à mão', body: 'Clique em qualquer robô para ver regra, último motivo, resultados e operações. Este tour volta pelo botão “?”.' },
];

export default function OnboardingTour({ onClose }: { onClose: () => void }) {
  const [step, setStep] = useState(0);
  const [rect, setRect] = useState<DOMRect | null>(null);
  const s = STEPS[step];
  useLayoutEffect(() => {
    const measure = () => { const el = s.target ? document.querySelector(`[data-tour="${s.target}"]`) : null; setRect(el ? el.getBoundingClientRect() : null); };
    measure(); window.addEventListener('resize', measure); return () => window.removeEventListener('resize', measure);
  }, [s.target]);
  useEffect(() => {
    const key = (e: KeyboardEvent) => { if (e.key === 'Escape') onClose(); if (e.key === 'ArrowRight' || e.key === 'Enter') next(); if (e.key === 'ArrowLeft') setStep(x => Math.max(0, x - 1)); };
    window.addEventListener('keydown', key); return () => window.removeEventListener('keydown', key);
  });
  function next() { if (step + 1 < STEPS.length) setStep(step + 1); else onClose(); }

  const pad = 8;
  const pop: React.CSSProperties = rect
    ? { top: Math.min(window.innerHeight - 230, rect.bottom + 14 > window.innerHeight - 230 ? Math.max(16, rect.top + 24) : rect.bottom + 14), left: Math.min(window.innerWidth - 380, Math.max(16, rect.left + Math.min(rect.width, 600) / 2 - 180)) }
    : { top: '50%', left: '50%', transform: 'translate(-50%,-50%)' };
  return <div className="ao-tour" role="dialog" aria-modal="true" aria-labelledby="ao-tour-title">
    {rect ? <div className="ao-tour-hole" style={{ top: rect.top - pad, left: rect.left - pad, width: rect.width + pad * 2, height: rect.height + pad * 2 }} /> : <div className="ao-tour-dim" />}
    <div className="ao-tour-pop" style={pop}>
      <small>Passo {step + 1} de {STEPS.length}</small>
      <h2 id="ao-tour-title">{s.title}</h2>
      <p>{s.body}</p>
      <div className="ao-tour-dots" aria-hidden>{STEPS.map((_, i) => <i key={i} className={i === step ? 'on' : ''} />)}</div>
      <footer>
        <button className="ao-btn-ghost" onClick={onClose}>Pular tour</button>
        <span>{step > 0 && <button className="ao-btn-ghost" onClick={() => setStep(step - 1)}>Voltar</button>}
          <button className="ao-btn" onClick={next} autoFocus>{step + 1 === STEPS.length ? 'Começar' : 'Próximo'}</button></span>
      </footer>
    </div>
  </div>;
}
