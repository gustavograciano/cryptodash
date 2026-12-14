import { useEffect, useRef, useState } from 'react';
import * as T from 'three';
import { OrbitControls } from 'three/addons/controls/OrbitControls.js';
import { createPalette, box, labelTexture } from '../office3d/materials';
import { desk, plant } from '../office3d/furniture';
import { robot, type RobotModel } from '../office3d/robots';
import type { CrewRobot } from '../office3d/crewTypes';
import { ACTIVITY, activityOf, agentColor, positionLabel, taskLine, type Activity, type Agent, type Tone } from './model';

/** O que muda de um andar para outro: textos, cores e o quadro da parede. A sala, as mesas e os robôs são os mesmos. */
export type OfficeAgent = { id: string; agent: string; name: string };
export type OfficeStatus = { act: Activity; label: string; verb: string; tone: Tone; color: string };
export type ScreenLine = { text: string; color?: string; size: number };
export type OfficeView<A extends OfficeAgent> = {
  status: (a: A) => OfficeStatus; color: (id: string) => string; screen: (a: A) => ScreenLine[];
  task: (a: A) => string; footer: (a: A) => string; board: (list: A[]) => ScreenLine[]; screenKey: (a: A) => string;
};
const paperPct = (a: Agent) => a.paper ? `Paper ${a.paper.returnPct >= 0 ? '+' : ''}${a.paper.returnPct.toLocaleString('pt-BR', { minimumFractionDigits: 2, maximumFractionDigits: 2 })}%` : null;
export const cryptoView: OfficeView<Agent> = {
  status: a => { const act = activityOf(a); return { act, ...ACTIVITY[act] }; },
  color: agentColor,
  screen: a => {
    const act = activityOf(a); const pnl = a.paper?.returnPct;
    return [
      { text: `${a.agent.toUpperCase()} · ${ACTIVITY[act].label}`, color: ACTIVITY[act].color, size: 30 },
      { text: positionLabel(a.signal), size: 44 },
      { text: paperPct(a) ?? 'Paper ainda não começou', color: pnl == null ? '#a9bccb' : pnl >= 0 ? '#70edbc' : '#ff8d8a', size: 28 },
    ];
  },
  task: taskLine,
  footer: a => paperPct(a) ?? positionLabel(a.signal),
  board: list => {
    const holding = list.filter(a => activityOf(a) !== 'watching' && activityOf(a) !== 'cut').length;
    return [
      { text: `MESA PAPER · ${list.length} AGENTES`, color: '#e8cc87', size: 46 },
      { text: `${holding} posicionado(s) · ${list.length - holding} em caixa`, size: 34 },
      { text: 'Dinheiro real bloqueado · decisões no fechamento diário UTC', color: '#a9c0cc', size: 24 },
    ];
  },
  screenKey: a => `${a.signal.asset}/${a.signal.weight}/${a.paper?.returnPct}/${a.cutStatus}`,
};

type Props<A extends OfficeAgent> = { agents: A[]; view?: OfficeView<A>; dimmed: Set<string>; selected: string | null; onSelect: (id: string | null) => void; onFail: () => void };
type Bot = RobotModel & { agent: OfficeAgent; screen: T.MeshBasicMaterial; ring: T.MeshBasicMaterial; screenKey: string; beacon: T.Mesh; glow: T.PointLight };

const COLS = 5, GAP_X = 7.6, GAP_Z = 8.4;
/** Duas fileiras de até 5 mesas; com 5 agentes ou menos, uma fileira centralizada. */
export const seatOf = (index: number, count = 10) => {
  const perRow = Math.min(COLS, Math.max(1, count)); const rows = Math.ceil(count / perRow); const row = Math.floor(index / perRow);
  const inRow = Math.min(perRow, count - row * perRow);
  return { x: (index % perRow - (inRow - 1) / 2) * GAP_X, z: rows === 1 ? 0 : row === 0 ? -GAP_Z / 2 : GAP_Z / 2 };
};

/** Escritório aberto com um robô por agente. Os rótulos HTML sobre cada robô são projetados a partir da cena 3D. */
export default function AgentOfficeScene<A extends OfficeAgent = Agent>({ agents, view: given, dimmed, selected, onSelect, onFail }: Props<A>) {
  const view = given ?? (cryptoView as unknown as OfficeView<A>);
  const viewRef = useRef(view); viewRef.current = view;
  const host = useRef<HTMLDivElement>(null);
  const labels = useRef(new Map<string, HTMLButtonElement>());
  const api = useRef<{ select: (id: string | null) => void; refresh: (list: A[], dim: Set<string>) => void } | null>(null);
  const cb = useRef({ onSelect, onFail }); cb.current = { onSelect, onFail };
  const [ready, setReady] = useState(false);
  const ids = agents.map(a => a.id).join('/');

  useEffect(() => {
    const container = host.current!; const motion = window.matchMedia('(prefers-reduced-motion: reduce)');
    let renderer: T.WebGLRenderer;
    try { renderer = new T.WebGLRenderer({ antialias: true, powerPreference: 'low-power' }); }
    catch { cb.current.onFail(); return; }
    renderer.setPixelRatio(Math.min(window.devicePixelRatio, 1.5));
    renderer.outputColorSpace = T.SRGBColorSpace; renderer.toneMapping = T.ACESFilmicToneMapping; renderer.toneMappingExposure = 1.02;
    renderer.shadowMap.enabled = true; renderer.shadowMap.type = T.PCFSoftShadowMap;
    container.prepend(renderer.domElement);
    renderer.domElement.setAttribute('aria-label', 'Escritório 3D com um robô por agente. Use a lista ao lado ou as setas do teclado para navegar.');

    const scene = new T.Scene(); scene.background = new T.Color('#0c1a2b'); scene.fog = new T.Fog('#0c1a2b', 60, 120);
    const p = createPalette(renderer); scene.environment = p.environment; scene.environmentIntensity = .5;
    scene.add(new T.HemisphereLight('#9bb8dc', '#3a3024', .7));
    const sun = new T.DirectionalLight('#ffe0b5', 1.6); sun.position.set(-14, 26, 18); sun.castShadow = true;
    sun.shadow.mapSize.set(2048, 2048); Object.assign(sun.shadow.camera, { left: -26, right: 26, top: 18, bottom: -18, far: 80 }); sun.shadow.bias = -.0004;
    scene.add(sun);
    const fill = new T.DirectionalLight('#7fb1e6', .5); fill.position.set(18, 12, -14); scene.add(fill);

    // Sala
    const room = new T.Group(); scene.add(room);
    box(room, p, [44, .24, 24], [0, -.12, 0], p.floor);
    box(room, p, [40, .02, 19], [0, .01, 0], p.carpet);
    box(room, p, [44, 5, .3], [0, 2.4, -12], p.wall);
    box(room, p, [44, 1.2, .2], [0, .6, -11.8], p.wood);
    for (const x of [-22, 22]) box(room, p, [.25, 5, 24], [x, 2.4, 0], p.wall);
    const board = p.own(new T.MeshBasicMaterial({ toneMapped: false }));
    const boardMesh = box(room, p, [14, 2.6, .06], [0, 3, -11.8], board);
    for (const [x, z] of [[-20.5, -10.5], [20.5, -10.5], [-20.5, 10.5], [20.5, 10.5], [0, -10.6]]) plant(room, p, x, z, 1.5);
    for (const x of [-16, -8, 8, 16]) box(room, p, [3.2, .06, .6], [x, 4.6, -11.7], p.light);

    const bots = new Map<string, Bot>();
    agents.forEach((a, i) => {
      const v = viewRef.current; const { x, z } = seatOf(i, agents.length); const color = v.color(a.id); const st = v.status(a);
      const station = desk(room, p, x, z, a.agent, a.name, a.id);
      const crew: CrewRobot = { id: a.id, name: a.agent, role: a.name, floor: 1, color, kind: 'Strategy', state: '', task: '', metricLabel: '', metricValue: '', metricSource: '', walletId: null, calls: 0, costUsd: 0, desk: null };
      const model = robot(p, crew);
      model.group.scale.setScalar(1.3); model.home.set(x + .55, 0, z - 1.25); model.group.position.copy(model.home); model.group.rotation.y = 0; scene.add(model.group);
      const ring = p.own(new T.MeshBasicMaterial({ color: st.color, toneMapped: false, transparent: true, opacity: .95 }));
      model.halo.material = ring; model.halo.visible = true; model.halo.scale.setScalar(1.25);
      station.hit.userData.agentId = a.id;
      // Farol de status sobre a cabeça: mesma cor do anel, visível mesmo com o robô atrás da mesa.
      const beacon = new T.Mesh(p.own(new T.OctahedronGeometry(.17, 0)), ring); beacon.position.y = 2.35; model.group.add(beacon);
      const glow = new T.PointLight(st.color, 2.2, 4.5, 2); glow.position.set(-.9, 1.9, .6); model.group.add(glow);
      bots.set(a.id, { ...model, agent: a, screen: station.screenMaterial, ring, screenKey: '', beacon, glow });
    });

    function refresh(list: A[], dim: Set<string>) {
      const v = viewRef.current;
      if (board.map) p.release(board.map);
      board.map = labelTexture(p, v.board(list), '#0c1c23', 1024, 256);
      board.needsUpdate = true; boardMesh.visible = true;
      for (const a of list) {
        const bot = bots.get(a.id); if (!bot) continue; bot.agent = a; const st = v.status(a);
        const key = v.screenKey(a);
        if (key !== bot.screenKey) { if (bot.screen.map) p.release(bot.screen.map); bot.screen.map = labelTexture(p, v.screen(a)); bot.screen.needsUpdate = true; bot.screenKey = key; }
        bot.ring.color.set(st.color); bot.glow.color.set(st.color);
        bot.glow.intensity = dim.has(a.id) ? 0 : st.act === 'watching' ? .6 : 2.4;
        bot.ring.opacity = dim.has(a.id) ? .15 : .95;
      }
    }

    // Câmera
    const camera = new T.PerspectiveCamera(38, 1, .1, 300);
    const controls = new OrbitControls(camera, renderer.domElement);
    controls.enableDamping = true; controls.dampingFactor = .08; controls.minPolarAngle = .35; controls.maxPolarAngle = 1.32;
    controls.minDistance = 5; controls.maxDistance = 70; controls.screenSpacePanning = true;
    const goalCam = new T.Vector3(), goalTarget = new T.Vector3(); let moving = true; let focus: string | null = selected;
    let width = 1, height = 1;
    function frame(id: string | null) {
      focus = id; moving = true;
      const bot = id ? bots.get(id) : null;
      if (bot) { goalTarget.copy(bot.group.position).add(new T.Vector3(-.4, 1.6, .4)); goalCam.copy(goalTarget).add(new T.Vector3(4.5, 4.2, 8.5)); }
      else {
        const oneRow = bots.size <= COLS;
        goalTarget.set(0, oneRow ? 1.4 : 0, oneRow ? -2.2 : 2.4);
        const fit = Math.max(1, 1.7 / Math.max(camera.aspect, .5));
        goalCam.set(0, (oneRow ? 14.5 : 19) * fit, (oneRow ? 25 : 25) * fit);
      }
      if (motion.matches) { camera.position.copy(goalCam); controls.target.copy(goalTarget); moving = false; }
    }
    function resize() {
      width = container.clientWidth; height = container.clientHeight;
      renderer.setSize(width, height); camera.aspect = width / Math.max(1, height); camera.updateProjectionMatrix(); frame(focus);
    }
    const ro = new ResizeObserver(resize); ro.observe(container); resize();
    camera.position.copy(goalCam).add(new T.Vector3(0, 8, 10)); controls.target.copy(goalTarget);
    controls.addEventListener('start', () => { moving = false; });

    // Clique em robô ou mesa
    const ray = new T.Raycaster(); const pt = new T.Vector2(); let down = [0, 0];
    const targets = () => [...bots.values()].map(b => b.group).concat(room.children.filter(o => o.userData.agentId) as T.Group[]);
    const onDown = (e: PointerEvent) => { down = [e.clientX, e.clientY]; };
    const onUp = (e: PointerEvent) => {
      if (Math.hypot(e.clientX - down[0], e.clientY - down[1]) > 6) return;
      const r = renderer.domElement.getBoundingClientRect(); pt.set((e.clientX - r.left) / r.width * 2 - 1, -(e.clientY - r.top) / r.height * 2 + 1);
      ray.setFromCamera(pt, camera);
      const hit = ray.intersectObjects(targets(), true).find(h => h.object.userData.agentId);
      cb.current.onSelect(hit ? hit.object.userData.agentId as string : null);
    };
    renderer.domElement.addEventListener('pointerdown', onDown); renderer.domElement.addEventListener('pointerup', onUp);
    const lost = (e: Event) => { e.preventDefault(); cb.current.onFail(); };
    renderer.domElement.addEventListener('webglcontextlost', lost);

    // Animação: cada atividade tem uma postura própria
    let raf = 0, last = 0, disposed = false;
    const tmp = new T.Vector3();
    function animate(now: number) {
      if (disposed) return; raf = requestAnimationFrame(animate);
      if (document.hidden || now - last < 1000 / 30) return;
      const dt = Math.min(.08, (now - (last || now)) / 1000); last = now; const t = now / 1000; const still = motion.matches;
      if (moving) { const k = 1 - Math.exp(-dt * 4.5); camera.position.lerp(goalCam, k); controls.target.lerp(goalTarget, k); if (camera.position.distanceTo(goalCam) < .03) moving = false; }
      controls.update();
      for (const [id, bot] of bots) {
        const act = viewRef.current.status(bot.agent as A).act; const phase = id.length;
        bot.body.position.y = still ? 0 : Math.sin(t * 1.4 + phase) * .02;
        bot.arms.forEach((arm, i) => {
          arm.rotation.x = still ? -.3 : act === 'holding' || act === 'carry' ? -1.6 + Math.sin(t * 10 + i * 2 + phase) * .12 : act === 'cut' ? .1 : -.25 + Math.sin(t * .8 + i) * .05;
        });
        bot.body.rotation.y = still ? 0 : act === 'watching' ? Math.sin(t * .5 + phase) * .45 : 0;
        bot.body.rotation.x = act === 'cut' ? .25 : 0;
        const pulse = id === focus ? 1.35 + Math.sin(t * 4) * .08 : 1.2;
        bot.halo.scale.setScalar(pulse);
        bot.beacon.rotation.y = still ? 0 : t * 1.5 + phase; bot.beacon.position.y = 2.35 + (still ? 0 : Math.sin(t * 2 + phase) * .06);
        const el = labels.current.get(id);
        if (el) {
          tmp.copy(bot.group.position).add(new T.Vector3(0, 3.45, 0)).project(camera);
          const x = (tmp.x + 1) * width / 2, y = (-tmp.y + 1) * height / 2;
          const show = tmp.z < 1 && x > 40 && x < width - 40 && y > 30 && y < height - 10 && (!focus || focus === id);
          el.style.display = show ? 'flex' : 'none'; el.style.transform = `translate3d(${x}px,${y}px,0) translate(-50%,-100%)`;
        }
      }
      renderer.render(scene, camera);
    }
    refresh(agents, new Set()); frame(selected); raf = requestAnimationFrame(animate);
    api.current = { select: frame, refresh };
    setReady(true);
    return () => {
      disposed = true; cancelAnimationFrame(raf); ro.disconnect(); controls.dispose();
      renderer.domElement.removeEventListener('pointerdown', onDown); renderer.domElement.removeEventListener('pointerup', onUp);
      renderer.domElement.removeEventListener('webglcontextlost', lost);
      p.dispose(); renderer.dispose(); renderer.domElement.remove(); api.current = null;
    };
    // A cena é reconstruída só quando muda o conjunto de agentes.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [ids]);

  useEffect(() => { api.current?.refresh(agents, dimmed); }, [agents, dimmed, ready]);
  useEffect(() => { api.current?.select(selected); }, [selected, ready]);

  return <div ref={host} className="ao-scene">
    <div className="ao-scene-labels">{agents.map(a => {
      const st = view.status(a);
      return <button key={a.id} ref={el => { if (el) labels.current.set(a.id, el); else labels.current.delete(a.id); }}
        className={`ao-bubble ${selected === a.id ? 'is-selected' : ''} ${dimmed.has(a.id) ? 'is-dimmed' : ''}`}
        onClick={() => onSelect(a.id)} aria-label={`${a.agent}: ${st.verb}. ${view.task(a)}`}>
        <span className="ao-bubble-head"><i style={{ background: view.color(a.id) }} /><strong>{a.agent}</strong><em className={`ao-tone-${st.tone}`}>{st.label}</em></span>
        <span className="ao-bubble-task">{view.task(a)}</span>
        <span className="ao-bubble-pnl">{view.footer(a)}</span>
      </button>;
    })}</div>
  </div>;
}
