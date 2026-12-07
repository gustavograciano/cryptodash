import { useEffect, useRef, useState } from 'react';
import * as T from 'three';
import { OrbitControls } from 'three/addons/controls/OrbitControls.js';
import { EffectComposer } from 'three/addons/postprocessing/EffectComposer.js';
import { RenderPass } from 'three/addons/postprocessing/RenderPass.js';
import { UnrealBloomPass } from 'three/addons/postprocessing/UnrealBloomPass.js';
import { OutputPass } from 'three/addons/postprocessing/OutputPass.js';
import { HDRLoader } from 'three/addons/loaders/HDRLoader.js';
import { createPalette } from './materials';
import { createWorld, floorY } from './world';
import type { CrewSnapshot, OfficeFocus } from './crewTypes';
import type { OfficeFloor } from '../researchTypes';

interface Props {
  floors: OfficeFloor[]; crew: CrewSnapshot; focus: OfficeFocus;
  actingAgent: string | null; onSelect: (value: OfficeFocus) => void;
}
type Engine = { focus: (value: OfficeFocus) => void; update: (crew: CrewSnapshot, active: string | null) => void; zoom: (ratio: number) => void };

export default function OfficeWorld({ floors, crew, focus, actingAgent, onSelect }: Props) {
  const host = useRef<HTMLDivElement>(null); const engine = useRef<Engine | null>(null);
  const callbacks = useRef({ onSelect }); callbacks.current = { onSelect };
  const labels = useRef(new Map<string, HTMLButtonElement>()); const [error, setError] = useState<string | null>(null);
  const crewIds = crew.robots.map(a => a.id).join('/');
  useEffect(() => {
    const container = host.current!; const motion = window.matchMedia('(prefers-reduced-motion: reduce)');
    let renderer: T.WebGLRenderer;
    try { renderer = new T.WebGLRenderer({ antialias: true, alpha: false, powerPreference: 'low-power' }); }
    catch { setError('O navegador não disponibilizou WebGL 2. Use os seletores de andar e agente ao lado ou ative a aceleração gráfica para explorar o prédio.'); return; }
    renderer.setPixelRatio(Math.min(window.devicePixelRatio, 1.35));
    renderer.outputColorSpace = T.SRGBColorSpace; renderer.toneMapping = T.ACESFilmicToneMapping; renderer.toneMappingExposure = .92;
    renderer.shadowMap.enabled = true; renderer.shadowMap.type = T.PCFSoftShadowMap;
    container.prepend(renderer.domElement); renderer.domElement.setAttribute('aria-label', 'Prédio 3D: arraste para girar, use a roda para aproximar, ou selecione um andar pelos botões');
    const scene = new T.Scene(); scene.background = new T.Color('#07152f'); scene.fog = new T.FogExp2('#102644', .0038);
    const p = createPalette(renderer); scene.environment = p.environment; scene.environmentIntensity = .42;
    scene.add(new T.HemisphereLight('#7b9ec9', '#413426', .55));
    const key = new T.DirectionalLight('#ffd69c', 1.7); key.position.set(-35, 70, 45); scene.add(key);
    key.target.position.set(0, 27, 0); scene.add(key.target); key.castShadow = true; key.shadow.mapSize.set(2048, 2048);
    key.shadow.camera.left = -25; key.shadow.camera.right = 25; key.shadow.camera.top = 42; key.shadow.camera.bottom = -42; key.shadow.camera.far = 180; key.shadow.bias = -.0003;
    const rim = new T.DirectionalLight('#699ed8', .75); rim.position.set(25, 30, -30); scene.add(rim);
    const light = new T.DirectionalLight('#ffe2bc', 1.15); light.position.set(5, 20, 14); light.castShadow = true;
    light.shadow.mapSize.set(1024, 1024); light.shadow.camera.left = -20; light.shadow.camera.right = 20;
    light.shadow.camera.top = 20; light.shadow.camera.bottom = -20; light.shadow.bias = -.0005;
    scene.add(light); scene.add(light.target);
    const camera = new T.PerspectiveCamera(39, 1, .08, 500);
    const controls = new OrbitControls(camera, renderer.domElement); controls.enableDamping = true; controls.dampingFactor = .09;
    controls.enablePan = true; controls.minPolarAngle = .25; controls.maxPolarAngle = Math.PI / 2 + .1;
    const world = createWorld(scene, p, floors, crew.robots);
    const composer = new EffectComposer(renderer); composer.addPass(new RenderPass(scene, camera));
    const bloom = new UnrealBloomPass(new T.Vector2(400, 400), .13, .28, 2.2); composer.addPass(bloom); composer.addPass(new OutputPass());
    let selected: OfficeFocus = focus; let visibleFloor = focus.floor; let nextCamera = new T.Vector3(); let nextTarget = new T.Vector3(); let transitioning = true;
    let width = 1, height = 1, last = 0, disposed = false, raf = 0; let backgroundImage: ImageBitmap | null = null;
    let panorama: T.Texture | null = null; const roomBackground = new T.Color('#07152f');
    new HDRLoader().load('/office/shanghai_bund_1k.hdr', texture => {
      if (disposed) { texture.dispose(); return; }
      texture.mapping = T.EquirectangularReflectionMapping; p.own(texture);
      const generator = new T.PMREMGenerator(renderer); const environment = p.own(generator.fromEquirectangular(texture)); generator.dispose();
      scene.environment = environment.texture; scene.environmentIntensity = .65; scene.environmentRotation.y = .59;
    }, undefined, () => { /* The local procedural environment remains usable offline. */ });
    const panoramaWidth = window.innerWidth > 900 ? 4096 : 2048;
    new T.ImageBitmapLoader().setOptions({ imageOrientation: 'flipY', resizeWidth: panoramaWidth, resizeHeight: panoramaWidth / 2 }).load('/office/shanghai_bund.jpg', bitmap => {
      if (disposed) { bitmap.close(); return; }
      backgroundImage = bitmap; const texture = p.own(new T.Texture(bitmap)); texture.needsUpdate = true;
      texture.colorSpace = T.SRGBColorSpace; texture.mapping = T.EquirectangularReflectionMapping; texture.flipY = false;
      panorama = texture; scene.background = selected.floor === null ? texture : roomBackground;
      scene.backgroundIntensity = .6; scene.backgroundBlurriness = 0;
      scene.backgroundRotation.set(-.22, 2.35, 0);
    }, undefined, () => { /* Keep the blue night background if the bundled photo cannot load. */ });
    function frameFor(value: OfficeFocus) {
      selected = value; world.setFocus(value); transitioning = true;
      scene.background = value.floor === null ? panorama ?? roomBackground : roomBackground;
      if (value.floor === null) {
        nextTarget.set(0, 32, 0); const distance = Math.max(109, 66 / (2 * Math.tan(T.MathUtils.degToRad(camera.fov / 2))));
        nextCamera.copy(nextTarget).add(new T.Vector3(.33, .17, 1).normalize().multiplyScalar(distance));
        controls.minDistance = 40; controls.maxDistance = 160; light.castShadow = false;
      } else {
        const y = floorY(value.floor);
        nextTarget.set(value.agentId ? -5.3 : 0, y + (value.agentId ? 1.3 : 1), value.agentId ? .1 : -.2);
        if (value.agentId && world.bots.has(value.agentId)) nextTarget.copy(world.bots.get(value.agentId)!.group.position).add(new T.Vector3(0, 1.3, .8));
        const offset = (value.agentId ? new T.Vector3(3.6, 3.5, 6.5) : new T.Vector3(15, 14, 23)).multiplyScalar(Math.max(1, (value.agentId ? .95 : 1.3) / camera.aspect));
        nextCamera.copy(nextTarget).add(offset);
        controls.minDistance = 3.3; controls.maxDistance = Math.max(55, offset.length() * 1.5); light.castShadow = true;
        light.position.set(5, y + 12, 12); light.target.position.set(0, y, 0); light.target.updateMatrixWorld();
      }
      if (motion.matches) { camera.position.copy(nextCamera); controls.target.copy(nextTarget); transitioning = false; }
    }
    function resize() {
      width = container.clientWidth; height = container.clientHeight;
      renderer.setSize(width, height); composer.setSize(width, height); camera.aspect = width / Math.max(height, 1); camera.updateProjectionMatrix();
      frameFor(selected);
    }
    const observer = new ResizeObserver(resize); observer.observe(container); resize(); frameFor(focus);
    camera.position.copy(nextCamera); controls.target.copy(nextTarget); controls.update();
    const pointer = new T.Vector2(); const ray = new T.Raycaster(); let down = [0, 0];
    const pointerDown = (event: PointerEvent) => { down = [event.clientX, event.clientY]; };
    const pointerUp = (event: PointerEvent) => {
      if (Math.hypot(event.clientX - down[0], event.clientY - down[1]) > 6) return;
      const rect = renderer.domElement.getBoundingClientRect(); pointer.set((event.clientX - rect.left) / rect.width * 2 - 1, -(event.clientY - rect.top) / rect.height * 2 + 1);
      ray.setFromCamera(pointer, camera);
      const hits = ray.intersectObjects(selected.floor === null ? world.floorTargets : [...world.deskTargets.filter(d => d.userData.floor === visibleFloor), ...[...world.bots.values()].filter(b => b.group.visible).map(b => b.group)], true);
      const hit = hits.find(h => selected.floor === null || h.object.userData.agentId);
      if (!hit) return;
      const agentId = hit.object.userData.agentId as string | undefined;
      const floor = agentId ? crew.robots.find(a => a.id === agentId)?.floor ?? selected.floor : hit.object.userData.floor as number;
      callbacks.current.onSelect({ floor, agentId: agentId ?? null });
    };
    const userMoved = () => { transitioning = false; };
    renderer.domElement.addEventListener('pointerdown', pointerDown); renderer.domElement.addEventListener('pointerup', pointerUp); controls.addEventListener('start', userMoved);
    const lost = (event: Event) => { event.preventDefault(); setError('A renderização 3D foi interrompida. Os dados e os seletores continuam disponíveis. Recarregue para tentar novamente.'); };
    renderer.domElement.addEventListener('webglcontextlost', lost);
    function project(id: string, position: T.Vector3, visible: boolean) {
      const element = labels.current.get(id); if (!element) return;
      const point = position.project(camera); const x = (point.x + 1) * width / 2, y = (-point.y + 1) * height / 2;
      element.style.display = visible && point.z < 1 && x > 0 && x < width - 5 && y > 15 && y < height - 20 ? 'flex' : 'none';
      element.style.transform = `translate3d(${x}px,${y}px,0)`;
    }
    function animate(now: number) {
      if (disposed) return; raf = requestAnimationFrame(animate);
      if (document.hidden || now - last < 1000 / 30) return;
      const dt = Math.min(.08, (now - (last || now)) / 1000); last = now;
      if (transitioning) {
        const amount = 1 - Math.exp(-dt * 5.5); camera.position.lerp(nextCamera, amount); controls.target.lerp(nextTarget, amount);
        if (camera.position.distanceTo(nextCamera) < .025) transitioning = false;
      }
      world.tick(now / 1000, dt, motion.matches);
      if (selected.agentId && world.bots.has(selected.agentId)) {
        const position = world.bots.get(selected.agentId)!.group.position;
        visibleFloor = Math.max(1, Math.min(16, Math.round(position.y / 3.5) + 1));
        world.setFocus({ floor: visibleFloor, agentId: selected.agentId });
        if (!transitioning) { const delta = position.clone().add(new T.Vector3(0, 1.3, .8)).sub(controls.target); camera.position.add(delta); controls.target.add(delta); }
      } else visibleFloor = selected.floor;
      controls.update();
      for (const floor of floors) project(`floor-${floor.number}`, new T.Vector3(14, floorY(floor.number) + 1.7, 5), selected.floor === null);
      for (const [id, bot] of world.bots) project(`bot-${id}`, bot.group.position.clone().add(new T.Vector3(0, 2.7, 0)), selected.floor !== null && bot.group.visible);
      composer.render();
    }
    world.update(crew, actingAgent); raf = requestAnimationFrame(animate);
    engine.current = { focus: frameFor, update: world.update, zoom: ratio => { transitioning = false; camera.position.sub(controls.target).multiplyScalar(ratio).add(controls.target); controls.update(); } };
    return () => {
      disposed = true; cancelAnimationFrame(raf); observer.disconnect(); controls.dispose(); bloom.dispose(); composer.dispose();
      renderer.domElement.removeEventListener('pointerdown', pointerDown); renderer.domElement.removeEventListener('pointerup', pointerUp); renderer.domElement.removeEventListener('webglcontextlost', lost);
      renderer.dispose(); p.dispose(); backgroundImage?.close(); scene.clear(); renderer.domElement.remove(); engine.current = null;
    };
  // The scene topology changes only when its roster changes, never on each price poll.
  // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [crewIds]);
  useEffect(() => { engine.current?.focus(focus); }, [focus.floor, focus.agentId]);
  useEffect(() => { engine.current?.update(crew, actingAgent); }, [crew, actingAgent]);
  return <div className="world-canvas" ref={host}>
    {error && <div className="world-render-error" role="alert">{error}</div>}
    <div className="world-label-layer" aria-label="Andares e robôs na cena">
      {floors.map(f => <button key={f.number} ref={el => { if (el) labels.current.set(`floor-${f.number}`, el); else labels.current.delete(`floor-${f.number}`); }} className="world-floor-label" onClick={() => onSelect({ floor: f.number, agentId: null })} aria-label={`Entrar no andar ${f.number}: ${f.name}`}><span>{String(f.number).padStart(2, '0')}</span><span className="world-floor-caption">{f.name}</span></button>)}
      {crew.robots.map(a => <button key={a.id} ref={el => { if (el) labels.current.set(`bot-${a.id}`, el); else labels.current.delete(`bot-${a.id}`); }} className={`world-robot-label ${a.id === focus.agentId ? 'selected' : ''}`} onClick={() => onSelect({ floor: a.floor, agentId: a.id })}>{a.name}<i style={{ backgroundColor: a.color }} /></button>)}
    </div>
    <div className="world-camera-controls" aria-label="Controles da câmera"><button onClick={() => engine.current?.zoom(.8)} aria-label="Aproximar câmera">+</button><button onClick={() => engine.current?.zoom(1.25)} aria-label="Afastar câmera">−</button><button onClick={() => onSelect({ floor: null, agentId: null })} aria-label="Ver prédio inteiro">⌂</button></div>
  </div>;
}
