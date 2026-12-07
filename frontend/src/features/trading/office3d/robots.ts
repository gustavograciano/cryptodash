import * as T from 'three';
import { RoundedBoxGeometry } from 'three/addons/geometries/RoundedBoxGeometry.js';
import { box, type Palette } from './materials';
import type { CrewRobot } from './crewTypes';

export function robot(p: Palette, definition: CrewRobot) {
  const g = new T.Group(); const body = new T.Group(); g.add(body);
  const coat = p.own(new T.MeshPhysicalMaterial({ color: definition.color, metalness: .42, roughness: .24, clearcoat: .9, clearcoatRoughness: .15 }));
  const round = (size: number[], y: number, mat: T.Material) => { const mesh = new T.Mesh(p.own(new RoundedBoxGeometry(size[0], size[1], size[2], 2, Math.min(...size) * .2)), mat); mesh.position.y = y; mesh.castShadow = true; body.add(mesh); return mesh; };
  round([.72, .64, .48], .92, coat);
  const helmet = new T.Mesh(p.own(new T.SphereGeometry(1, 32, 20)), coat); helmet.scale.set(.55, .43, .46); helmet.position.y = 1.65; helmet.castShadow = true; body.add(helmet);
  const visor = new T.Mesh(p.own(new T.SphereGeometry(1, 24, 12, .7, 1.74, .9, 1.3)), p.black); visor.scale.set(.562, .435, .475); visor.position.y = 1.65; body.add(visor);
  const band = new T.Mesh(p.own(new T.TorusGeometry(.54, .035, 6, 24, Math.PI)), p.silver); band.position.y = 1.65; body.add(band);
  const eye = p.own(new T.MeshBasicMaterial({ color: '#91fff0', toneMapped: false }));
  for (const side of [-1, 1]) {
    box(body, p, [.12, .065, .035], [side * .19, 1.68, .458], eye);
    const ear = new T.Mesh(p.cylinder, p.silver); ear.scale.set(.2, .13, .2); ear.rotation.z = Math.PI / 2; ear.position.set(side * .56, 1.65, 0); body.add(ear);
    const leg = box(body, p, [.23, .44, .23], [side * .23, .33, 0], coat); box(leg, p, [1.15, .4, 1.65], [0, -.45, .15], p.dark);
  }
  const arms = [-1, 1].map(side => {
    const arm = new T.Group(); arm.position.set(side * .5, 1.13, 0); body.add(arm);
    const joint = new T.Mesh(p.sphere, p.silver); joint.scale.setScalar(.13); arm.add(joint);
    box(arm, p, [.21, .46, .22], [0, -.22, 0], coat); box(arm, p, [.23, .16, .25], [0, -.48, .02], p.silver); return arm;
  });
  const badge = box(body, p, [.22, .12, .025], [0, 1.04, .26], p.brass);
  g.traverse(o => { if (o instanceof T.Mesh) o.userData.agentId = definition.id; });
  const halo = new T.Mesh(p.own(new T.TorusGeometry(.65, .035, 6, 30)), p.cyan); halo.rotation.x = Math.PI / 2; halo.position.y = .03; g.add(halo); halo.visible = false;
  return { group: g, body, arms, halo, badge, definition, home: new T.Vector3(), target: new T.Vector3(), walking: false };
}
export type RobotModel = ReturnType<typeof robot>;
