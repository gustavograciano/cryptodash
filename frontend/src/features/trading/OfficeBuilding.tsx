import type { OfficeFloor } from './researchTypes';
import { stateLabel, tone } from './WorkspaceHeader';

function Room({ y, variant }: { y: number; variant: number }) {
  return <g aria-hidden="true"><rect x="211" y={y + 5} width="410" height="31" fill={variant % 2 ? '#b29c7d' : '#b0aaa0'} opacity=".32" />
    {[0, 1, 2, 3].map(i => <g key={i} transform={`translate(${232 + i * 96},${y + 9})`}>
      {variant % 4 === 0 ? <><rect width="31" height="25" rx="1" fill="#152c3e" /><path d="M5 5h20M5 10h20M5 15h20M5 20h20" stroke="#6e969a" strokeWidth="2" /><circle cx="24" cy="5" r="1.5" fill="#70d9c4" /></> : variant % 4 === 1 && i === 2 ? <><rect x="2" y="13" width="49" height="13" rx="3" fill="#a36d4b" /><path d="M9 14V5h33v9" fill="#c09e77" /><ellipse cx="25" cy="30" rx="22" ry="3" fill="#23394a" /></> : <><path d="M0 22h62l-7 4H-4z" fill="#d0aa79" /><rect x="11" width="27" height="16" rx="1" fill="#142c3d" /><path d="M14 11l5-4 5 3 5-6 6 2" fill="none" stroke="#82bec2" strokeWidth="1.4" /><path d="M24 16v5M5 26v7M51 26v7" stroke="#6d5c4e" strokeWidth="2" /><ellipse cx="37" cy="31" rx="7" ry="3" fill="#233340" /><rect x="32" y="23" width="9" height="8" rx="3" fill="#324b59" />{i % 2 === 0 && <><circle cx="40" cy="18" r="3.2" fill="#bb9275" /><path d="M35 22q5-4 9 0v7H35z" fill="#31516a" /></>}</>}
    </g>)}
    <path d={`M202 ${y + 35}h426`} stroke="#b79870" strokeWidth="1" /><rect x="490" y={y + 3} width="5" height="35" fill="#d6c7ac" opacity=".6" />
    <rect x="607" y={y + 22} width="11" height="14" rx="2" fill="#775f49" /><path d={`M613 ${y + 22}q-15-15-5-17q6 0 5 12q10-20 14-11q3 7-14 16`} fill="#496b59" />
  </g>;
}

export default function OfficeBuilding({ floors, selected, onSelect }: { floors: OfficeFloor[]; selected: number; onSelect: (number: number) => void }) {
  return <svg className="office-tower" viewBox="0 0 1010 970" role="group" aria-label="Prédio virtual de 16 andares; selecione um andar para inspecionar sua função">
    <defs><linearGradient id="office-sky" x2="0" y2="1"><stop stopColor="#112a55" /><stop offset=".7" stopColor="#1a3452" /><stop offset="1" stopColor="#637579" /></linearGradient><linearGradient id="office-glass" x2="1" y2="1"><stop stopColor="#e4d1a6" stopOpacity=".16" /><stop offset=".5" stopColor="#729aaf" stopOpacity=".05" /><stop offset="1" stopColor="#ffd79e" stopOpacity=".15" /></linearGradient><linearGradient id="office-side"><stop stopColor="#263a4a" /><stop offset="1" stopColor="#142939" /></linearGradient><linearGradient id="office-core"><stop stopColor="#d4b77e" /><stop offset="1" stopColor="#a08e70" /></linearGradient><radialGradient id="office-pool"><stop stopColor="#63c4d3" /><stop offset="1" stopColor="#245c77" /></radialGradient></defs>
    <g aria-hidden="true"><rect width="1010" height="970" fill="url(#office-sky)" />
      {Array.from({ length: 30 }, (_, i) => <circle key={i} cx={(i * 137 + 35) % 1000} cy={25 + (i * 83) % 410} r={i % 3 === 0 ? 1.6 : .8} fill="#d5e6e7" opacity=".45" />)}
      <path d="M0 535Q150 425 295 530T660 500T1010 490V920H0" fill="#13273b" opacity=".7" />
      {Array.from({ length: 30 }, (_, i) => <g key={i}><rect x={i * 37 - 5} y={615 + (i * 43) % 110} width={27 + i % 11} height="250" fill={i % 2 ? '#172f42' : '#213c4c'} />{Array.from({ length: 6 }, (_, j) => <path key={j} d={`M${i * 37 + 2} ${650 + (i * 43) % 110 + j * 22}h4m5 0h4m5 0h4`} stroke={j % 2 ? '#bda680' : '#80a8b0'} strokeWidth="3" opacity=".42" />)}</g>)}
      <path d="M0 900L280 812l540 14 190 81v63H0" fill="#263e42" /><path d="M46 919l242-71 499 13 180 58-220 51H183z" fill="#8c9281" />
      <path d="M155 899l192-32 339 20-184 39z" fill="#172d38" /><path d="M164 896l184-27 328 18-175 32z" fill="url(#office-pool)" /><path d="M186 893l276 18m-215-28 278 19m-220-26 278 17" stroke="#9fd5d0" opacity=".35" />
      <ellipse cx="475" cy="850" rx="290" ry="36" fill="#0b1e28" opacity=".7" />
      <path d="M147 118l64-31 485 11 32 30v675l-78 34H147z" fill="#142b3b" /><path d="M650 126l78-33v710l-78 34z" fill="url(#office-side)" />
      <path d="M147 118l54-26v711l-54 35z" fill="url(#office-core)" /><rect x="158" y="138" width="28" height="648" fill="#1b303e" />
      {Array.from({ length: 16 }, (_, i) => <g key={i}><rect x="163" y={147 + i * 40} width="7" height="23" fill="#82908a" opacity=".6" /><rect x="174" y={147 + i * 40} width="7" height="23" fill="#c3bd9f" opacity=".6" /></g>)}
      <path d="M198 117l70-34 437 5 36 35-87 23z" fill="#b0a486" /><path d="M220 111l62-25 394 8 34 24-67 18z" fill="#415553" />
      <path d="M238 106l47-17 132 5-44 18z" fill="#67b9c1" opacity=".7" /><path d="M438 113l54-20 120 4-47 19z" fill="#1c3340" />
      {[290, 596, 658].map((x, i) => <g key={x}><path d={`M${x} 105v-28`} stroke="#776d52" strokeWidth="4" /><path d={`M${x} 79q-28-26-28-8q6 12 27 14q-10-31 7-27q12 7-3 27q31-21 30-2q-6 10-30 2`} fill={i === 0 ? '#759b70' : '#547f61'} /></g>)}
      <text x="169" y="124" textAnchor="middle" fontSize="13" fill="#f6e6bc" fontFamily="Bahnschrift, sans-serif">Q</text>
    </g>
    {floors.map(f => {
      const y = 133 + (16 - f.number) * 43; const active = selected === f.number; const status = tone(f.state);
      return <g key={f.number} className={`office-floor ${active ? 'selected' : ''} floor-${status}`} role="button" tabIndex={0} aria-pressed={active} aria-label={`Andar ${f.number}: ${f.name}. ${stateLabel(f.state)}`} onClick={() => onSelect(f.number)} onKeyDown={e => { if (e.key === 'Enter' || e.key === ' ') { e.preventDefault(); onSelect(f.number); } }}>
        <rect className="floor-hit" x="202" y={y} width="782" height="42" fill="transparent" />
        <rect x="203" y={y + 1} width="446" height="38" fill={active ? '#356477' : '#263c49'} /><Room y={y} variant={f.number} />
        <rect x="203" y={y + 1} width="446" height="38" fill="url(#office-glass)" />
        <path d={`M649 ${y + 1}l78-32v38l-78 32z`} fill={active ? '#427385' : '#304851'} opacity=".75" />
        <path className="floor-slab" d={`M201 ${y + 40}h449l79-33v5l-79 33H201z`} fill={active ? '#70d8d0' : '#c8b88b'} />
        <path d={`M311 ${y + 1}v38m112-38v38m111-38v38m111-38v38`} stroke="#c0b59c" strokeWidth="3" opacity=".75" />
        <path className="floor-guide" d={`M718 ${y + 8}l33 11h26`} fill="none" stroke={active ? '#76ded8' : '#8faaa9'} opacity={active ? 1 : .55} />
        <circle className="floor-led" cx="785" cy={y + 19} r="3.5" /><text x="802" y={y + 25} fontSize="17" fontFamily="Bahnschrift, sans-serif" fill={active ? '#e9f7f3' : '#d4dfdf'}><tspan fill={active ? '#70e1d5' : '#c9b986'}>{String(f.number).padStart(2, '0')}</tspan><tspan dx="12">{f.name}</tspan></text>
      </g>;
    })}
    <g aria-hidden="true"><path d="M201 825h449l79-33v34l-79 36H201z" fill="#c2b38f" /><rect x="219" y="824" width="414" height="23" fill="#cdd6d0" opacity=".5" /><rect x="360" y="820" width="118" height="36" fill="#1a3445" /><text x="419" y="840" textAnchor="middle" fill="#e8d3a5" fontSize="12" fontFamily="Bahnschrift, sans-serif">CriptoDash Quant</text>
      {[122, 756, 831, 99].map((x, i) => <g key={x}><path d={`M${x} ${856 + i * 8}v-49`} stroke="#7f7359" strokeWidth="5" /><path d={`M${x} ${808 + i * 8}q-40-33-34-10q8 13 35 17q-15-39 5-34q18 10-3 34q42-32 38-5q-9 15-38 6`} fill="#416e59" /></g>)}
      <path d="M443 861l-27 59h62l-3-60" fill="#b0b198" opacity=".65" /><path d="M350 930h270" stroke="#b3c7bb" opacity=".4" />
    </g>
  </svg>;
}
