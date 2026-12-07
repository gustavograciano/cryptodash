import * as T from 'three';
import { box, labelTexture, type Palette } from './materials';
import { bookcase, chair, conference, desk, plant } from './furniture';
import { robot, type RobotModel } from './robots';
import { landscape, palm } from './landscape';
import type { CrewRobot, CrewSnapshot, OfficeFocus } from './crewTypes';
import type { OfficeFloor } from '../researchTypes';

export const LEVEL = 3.5;
export const floorY = (floor: number) => (floor - 1) * LEVEL;
function batchStatic(root: T.Group) {
  root.updateMatrixWorld(true); const inverse = root.matrixWorld.clone().invert();
  const batches = new Map<string, T.Mesh[]>();
  root.traverse(o => {
    if (!(o instanceof T.Mesh) || Array.isArray(o.material) || !o.material.visible) return;
    const key = `${o.geometry.uuid}/${o.material.uuid}/${o.castShadow}/${o.receiveShadow}`;
    batches.set(key, [...(batches.get(key) ?? []), o]);
  });
  for (const meshes of batches.values()) {
    if (meshes.length < 3) continue;
    const source = meshes[0]; const batch = new T.InstancedMesh(source.geometry, source.material, meshes.length);
    batch.castShadow = source.castShadow; batch.receiveShadow = source.receiveShadow;
    meshes.forEach((mesh, i) => { batch.setMatrixAt(i, inverse.clone().multiply(mesh.matrixWorld)); mesh.removeFromParent(); }); root.add(batch);
  }
}
export function createWorld(scene: T.Scene, p: Palette, floors: OfficeFloor[], crew: CrewRobot[]) {
  const tower = new T.Group(); scene.add(tower);
  const floorGroups = new Map<number, T.Group>(); const floorTargets: T.Object3D[] = []; const deskTargets: T.Object3D[] = [];
  const monitors = new Map<string, ReturnType<typeof desk>>(); const bots = new Map<string, RobotModel & { path: T.Vector3[]; screenKey: string }>();
  const lift = new T.Group(); scene.add(lift);
  box(lift, p, [3.2, 58, 3], [-14.2, 28, -.5], p.dark);
  for (const x of [-15.8, -12.6]) box(lift, p, [.15, 59, 3.2], [x, 28, -.5], p.brass);
  box(lift, p, [3.1, 58, .04], [-14.2, 28, 1.05], p.glass);
  const cab = new T.Group(); cab.position.set(-14.2, 1.4, -.5); lift.add(cab);
  box(cab, p, [2.6, 2.7, 2.6], [0, 0, 0], p.glass); box(cab, p, [2.8, .1, 2.8], [0, -1.3, 0], p.brass); box(cab, p, [2.8, .08, 2.8], [0, 1.35, 0], p.light);
  const letters = p.own(new T.MeshBasicMaterial({ map: labelTexture(p, [{ text: 'C R I P T O D A S H', color: '#e0c98f', size: 48 }, { text: 'Escritório de pesquisa', color: '#a5c0c4', size: 28 }]), toneMapped: false }));
  box(lift, p, [2.6, 1.5, .05], [-14.2, 57.6, 1.1], letters);

  for (const floor of floors) {
    const n = floor.number; const room = new T.Group(); room.position.y = floorY(n); floorGroups.set(n, room); tower.add(room);
    const members = crew.filter(a => a.floor === n); const crowded = members.length > 1;
    box(room, p, [25, .24, 13], [0, 0, 0], p.floor, true);
    box(room, p, [25.3, .16, .3], [0, -.05, 6.5], p.brass); box(room, p, [25.2, .045, .08], [0, .06, 6.67], p.light);
    for (const x of [-12.45, 12.45]) {
      for (const z of [-6.3, 0, 6.3]) box(room, p, [.18, 3.5, .18], [x, 1.65, z], p.brass);
      box(room, p, [.025, 3.1, 12.4], [x, 1.75, 0], p.glass);
    }
    if (n === 16) {
      box(room, p, [12, .25, 5.3], [-3.5, .15, -.5], p.cream); box(room, p, [11.5, .15, 4.8], [-3.5, .33, -.5], p.pool);
      for (const x of [4, 7, 10]) { box(room, p, [1.3, .35, 3.1], [x, .4, 1], p.cream); box(room, p, [1.2, .15, 1.2], [x, .85, -.2], p.carpet); }
      for (const x of [-10, 2, 10]) palm(room, p, x, -5, .9);
      for (const x of [-12.3, 12.3]) box(room, p, [.05, 1, 13], [x, .65, 0], p.glass);
      box(room, p, [25, 1, .05], [0, .65, 6.2], p.glass);
      for (let i = 0; i < 18; i++) box(room, p, [.055, .1, .055], [-11 + i * 1.3, 2.6 + Math.sin(i / 17 * Math.PI) * .6, -4], p.light);
    } else {
      box(room, p, [25, 3.3, .18], [0, 1.7, -6.25], p.wall);
      box(room, p, [25, 1.35, .12], [0, .75, -6.1], p.wood);
      const board = p.own(new T.MeshBasicMaterial({ map: labelTexture(p, [{ text: floor.name, color: '#e8cc87', size: 46 }, { text: floor.function, color: '#b2c8c7', size: 24 }]), toneMapped: false }));
      box(room, p, [7.8, 1.45, .05], [-1, 2.13, -6.08], board);
      for (const x of [-12.3, -4, 4, 12.3]) box(room, p, [.12, 3.25, .12], [x, 1.7, 6.2], p.brass);
      if (n === 4) conference(room, p);
      else if (n === 2) {
        for (const x of [0, 3, 6, 9]) {
          box(room, p, [1.8, 2.6, 1], [x, 1.5, -4.5], p.dark);
          for (let i = 0; i < 9; i++) { box(room, p, [1.55, .12, .04], [x, .45 + i * .26, -3.98], p.silver); box(room, p, [.08, .05, .05], [x + .5, .45 + i * .26, -3.94], p.cyan); }
        }
      } else if ([3, 8, 10, 15].includes(n)) bookcase(room, p, 8);
      else if (!crowded) {
        chair(room, p, 7, -4); chair(room, p, 9.5, -4);
        box(room, p, [3.6, .1, 1.4], [8.2, .72, -2.5], p.wood);
      }
      box(room, p, [crowded ? 23 : 11.5, .025, crowded ? 10 : 5], [crowded ? 0 : -4, .14, .2], p.carpet);
      for (const agent of members) {
        const x = agent.seat === undefined ? -5.5 : [-8, 0, 8][agent.seat % 3];
        const z = agent.seat === undefined ? .6 : agent.seat < 3 ? -2.8 : 2.8;
        const scale = crowded ? .88 : 1;
        const workstation = desk(room, p, x, z, agent.name, agent.role, agent.id); workstation.group.scale.setScalar(scale);
        workstation.hit.userData.floor = n; monitors.set(agent.id, workstation); deskTargets.push(workstation.hit);
        const model = robot(p, agent); model.group.scale.setScalar(crowded ? 1 : 1.15); model.home.set(x + .55 * scale, floorY(n) + .16, z - 1.25 * scale); model.group.position.copy(model.home); scene.add(model.group);
        bots.set(agent.id, { ...model, path: [], screenKey: '' });
      }
      plant(room, p, 11, 4.4, 1.4); plant(room, p, -11, -4.8, 1.25);
    }
    const hit = box(room, p, [25, 3.3, .2], [0, 1.6, 6.8], p.own(new T.MeshBasicMaterial({ visible: false }))); hit.userData.floor = n; floorTargets.push(hit);
  }
  const city = new T.Group(); scene.add(city); landscape(city, p);
  floorGroups.forEach(batchStatic); batchStatic(city);
  const highlight = box(scene, p, [25.5, .05, .08], [0, -1, 6.9], p.cyan);
  let focus: OfficeFocus = { floor: null, agentId: null }; let active: string | null = null;

  function update(data: CrewSnapshot, actingAgent: string | null) {
    active = actingAgent;
    for (const [id, bot] of bots) {
      const definition = data.robots.find(a => a.id === id); if (!definition) continue; bot.definition = definition;
      const monitor = monitors.get(id)!;
      const key = `${definition.metricLabel}/${definition.metricValue}/${definition.state}`;
      if (key !== bot.screenKey) {
        if (monitor.screenMaterial.map) p.release(monitor.screenMaterial.map);
        monitor.screenMaterial.map = labelTexture(p, [{ text: definition.metricLabel, size: 25 }, { text: definition.metricValue, color: definition.metricValue.startsWith('-') ? '#ff8d8a' : '#70edbc', size: 49 }, { text: definition.state === 'Thinking' ? 'Analisando…' : definition.kind === 'Anthropic' ? 'Consultoria Anthropic' : definition.desk ? `${definition.desk.environment} / ${definition.desk.strategyVersion}` : 'Motor do CriptoDash', size: 20, color: '#b6c3c3' }]);
        monitor.screenMaterial.needsUpdate = true; bot.screenKey = key;
      }
      const running = data.runs.find(r => r.state === 'Running' || r.state === 'Queued');
      const waitAtMeeting = definition.kind === 'Anthropic' && (!!running || actingAgent !== null) && id !== actingAgent;
      const index = data.robots.filter(a => a.kind === 'Anthropic').findIndex(a => a.id === id);
      const target = waitAtMeeting ? new T.Vector3(-5 + (index % 4) * 3.3, floorY(4) + .16, index < 4 ? -2.5 : 2.5) : bot.home.clone();
      if (!bot.target.equals(target)) {
        bot.target.copy(target);
        bot.path = Math.abs(bot.group.position.y - target.y) > 1 ? [new T.Vector3(-14.2, bot.group.position.y, 2), new T.Vector3(-14.2, target.y, 2), target] : [target];
      }
      bot.halo.visible = id === actingAgent || id === focus.agentId;
    }
  }
  function setFocus(value: OfficeFocus) {
    focus = value; const selected = value.floor;
    floorGroups.forEach((group, n) => { group.visible = selected === null || n === selected; });
    lift.visible = selected === null; city.visible = selected === null;
    bots.forEach(bot => { bot.group.visible = selected === null || Math.abs(bot.group.position.y - floorY(selected)) < 3; bot.halo.visible = bot.definition.id === active || bot.definition.id === value.agentId; });
    highlight.visible = selected !== null; if (selected !== null) highlight.position.y = floorY(selected) + .2;
  }
  function tick(time: number, dt: number, reducedMotion: boolean) {
    bots.forEach(bot => {
      const next = bot.path[0]; const walking = !!next && bot.group.position.distanceTo(next) > .05;
      if (next) {
        if (reducedMotion) { bot.group.position.copy(bot.target); bot.path = []; }
        else {
          const direction = next.clone().sub(bot.group.position); const distance = direction.length();
          bot.group.position.add(direction.normalize().multiplyScalar(Math.min(distance, dt * (Math.abs(direction.y) > .5 ? 13 : 5))));
          if (distance < .1) bot.path.shift(); else if (Math.abs(direction.y) < .5) bot.group.rotation.y = Math.atan2(direction.x, direction.z);
        }
      }
      if (!walking) bot.group.rotation.y = 0;
      bot.walking = walking;
      bot.body.position.y = reducedMotion ? 0 : walking ? Math.abs(Math.sin(time * 8)) * .07 : Math.sin(time * 1.4) * .018;
      bot.arms.forEach((arm, i) => { arm.rotation.x = reducedMotion ? 0 : walking ? Math.sin(time * 8 + i * Math.PI) * .6 : bot.definition.id === active ? -1.65 + Math.sin(time * 9 + i * 2) * .1 : -.3; });
      if (focus.floor !== null) bot.group.visible = Math.abs(bot.group.position.y - floorY(focus.floor)) < 2;
    });
    const moving = [...bots.values()].find(b => b.walking); if (moving) cab.position.y = T.MathUtils.damp(cab.position.y, moving.group.position.y + 1.3, 3, dt);
  }
  return { bots, floorTargets, deskTargets, setFocus, update, tick };
}
