import * as T from 'three';
import { RoundedBoxGeometry } from 'three/addons/geometries/RoundedBoxGeometry.js';
import { box, type Palette } from './materials';
import { cityscape } from './cityscape';

export function palm(parent: T.Object3D, p: Palette, x: number, z: number, size = 1) {
  const root = new T.Group(); root.position.set(x, 0, z); root.scale.setScalar(size); parent.add(root);
  const curve = new T.CatmullRomCurve3([new T.Vector3(), new T.Vector3(.1, 1.6, 0), new T.Vector3(.28, 3.2, .08), new T.Vector3(.4, 4.2, .16)]);
  root.add(new T.Mesh(p.own(new T.TubeGeometry(curve, 10, .12, 8, false)), p.wood));
  const leafGeometry = new T.BufferGeometry(); const positions: number[] = []; const indices: number[] = [];
  for (let i = 0; i <= 12; i++) { const t = i / 12; const width = Math.sin(t * Math.PI) * .18; positions.push(t * 2, Math.sin(t * Math.PI) * .6 - t * t * .8, -width, t * 2, Math.sin(t * Math.PI) * .6 - t * t * .8, width); if (i < 12) { const n = i * 2; indices.push(n, n + 1, n + 2, n + 1, n + 3, n + 2); } }
  leafGeometry.setAttribute('position', new T.Float32BufferAttribute(positions, 3)); leafGeometry.setIndex(indices); leafGeometry.computeVertexNormals(); p.own(leafGeometry);
  const leaves = p.own(new T.MeshStandardMaterial({ color: '#28563a', side: T.DoubleSide, roughness: .8 }));
  for (let i = 0; i < 10; i++) { const leaf = new T.Mesh(leafGeometry, leaves); leaf.position.set(.4, 4.1, .16); leaf.rotation.y = i * Math.PI / 5; leaf.rotation.z = i % 3 * .15; root.add(leaf); }
}
export function landscape(parent: T.Group, p: Palette) {
  cityscape(parent, p);
  box(parent, p, [80, .5, 38], [0, -.6, 3], p.road);
  box(parent, p, [38, .32, 20], [0, -.2, 0], p.floor);
  for (const side of [-1, 1]) {
    box(parent, p, [9, .16, 13], [side * 19, -.02, -1], p.carpet);
    for (let i = 0; i < 4; i++) palm(parent, p, side * (16 + i % 2 * 4), -6 + i * 3.5, 1.2);
    for (let i = 0; i < 8; i++) box(parent, p, [.18, .55, .18], [side * 14, .2, -6 + i * 2.1], p.light);
  }
  box(parent, p, [18, .2, 5.8], [0, -.03, 11.7], p.cream); box(parent, p, [17.4, .12, 5.2], [0, .08, 11.7], p.pool);
  box(parent, p, [70, .025, .14], [0, -.32, 22], p.cream);
  for (const [i, x] of [-15, -4, 8].entries()) {
    const car = new T.Group(); car.position.set(x, -.25, 20); parent.add(car);
    const material = p.own(new T.MeshPhysicalMaterial({ color: ['#671c27', '#252c36', '#ae9d7f'][i], roughness: .22, metalness: .6, clearcoat: 1 }));
    const body = new T.Mesh(p.own(new RoundedBoxGeometry(4.4, .6, 1.8, 2, .18)), material); body.position.y = .65; body.castShadow = true; car.add(body);
    const roof = new T.Mesh(p.own(new RoundedBoxGeometry(2.5, .7, 1.6, 2, .22)), p.black); roof.position.set(-.2, 1.14, 0); car.add(roof);
    for (const side of [-1, 1]) for (const axle of [-1.3, 1.3]) { const wheel = new T.Mesh(p.cylinder, p.dark); wheel.scale.set(.36, .2, .36); wheel.rotation.x = Math.PI / 2; wheel.position.set(axle, .4, side * .88); car.add(wheel); }
    for (const side of [-1, 1]) box(car, p, [.04, .12, .4], [2.22, .75, side * .55], p.light);
  }
}
