import * as T from 'three';
import { RoundedBoxGeometry } from 'three/addons/geometries/RoundedBoxGeometry.js';
import { box, labelTexture, type Palette } from './materials';

export function plant(parent: T.Object3D, p: Palette, x: number, z: number, scale = 1) {
  const g = new T.Group(); g.position.set(x, 0, z); g.scale.setScalar(scale); parent.add(g);
  const pot = new T.Mesh(p.cylinder, p.pot); pot.scale.set(.3, .55, .3); pot.position.y = .28; g.add(pot);
  for (let i = 0; i < 6; i++) { const leaf = new T.Mesh(p.sphere, p.leaves); leaf.scale.set(.19, .6, .1); leaf.position.set(Math.sin(i * 2) * .2, .9 + (i % 2) * .25, Math.cos(i * 2) * .2); leaf.rotation.z = Math.sin(i * 2) * .65; g.add(leaf); }
}
export function chair(parent: T.Object3D, p: Palette, x: number, z: number) {
  const g = new T.Group(); g.position.set(x, 0, z); parent.add(g);
  box(g, p, [.95, .18, .9], [0, .75, 0], p.leather, true); box(g, p, [.95, 1.1, .18], [0, 1.25, -.42], p.leather, true);
  box(g, p, [.1, .6, .1], [0, .4, 0], p.silver); box(g, p, [1.1, .08, .1], [0, .1, 0], p.silver); box(g, p, [.1, .08, 1.1], [0, .1, 0], p.silver);
  for (const side of [-1, 1]) box(g, p, [.08, .5, .65], [side * .55, 1, 0], p.leather);
}
export function desk(parent: T.Object3D, p: Palette, x: number, z: number, name: string, role: string, agentId?: string) {
  const g = new T.Group(); g.position.set(x, 0, z); parent.add(g);
  const topGeo = p.own(new RoundedBoxGeometry(4.7, .2, 2.2, 2, .06));
  const top = new T.Mesh(topGeo, p.wood); top.position.y = 1.35; top.castShadow = top.receiveShadow = true; g.add(top);
  box(g, p, [4.5, 1.2, .18], [0, .65, .88], p.wood, true);
  for (const side of [-1, 1]) { box(g, p, [.8, 1.25, 1.9], [side * 1.8, .67, 0], p.wood, true); box(g, p, [.82, .035, 1.93], [side * 1.8, .74, 0], p.brass); }
  box(g, p, [4.4, .045, .05], [0, .15, 1], p.brass); box(g, p, [2.1, .025, 1.2], [.6, 1.465, .12], p.carpet);
  const screen = box(g, p, [1.7, .95, .07], [-.85, 2.03, -.48], p.black, true); screen.rotation.x = -.13;
  box(g, p, [.1, .35, .1], [-.85, 1.65, -.48], p.silver); box(g, p, [.65, .03, .4], [-.85, 1.48, -.48], p.black);
  const screenMaterial = p.own(new T.MeshBasicMaterial({ map: labelTexture(p, [{ text: name, size: 29 }, { text: 'Aguardando dados', color: '#b6c6c1', size: 42 }]), toneMapped: false }));
  const face = box(g, p, [1.6, .84, .01], [-.85, 2.04, -.425], screenMaterial); face.rotation.x = -.13;
  box(g, p, [1.1, .035, .4], [.5, 1.49, -.65], p.black);
  for (let i = 0; i < 5; i++) box(g, p, [.95, .008, .018], [.5, 1.515, -.8 + i * .07], p.silver);
  box(g, p, [.25, .04, .35], [1.35, 1.49, -.6], p.black); box(g, p, [.45, .025, .7], [-1.7, 1.48, .2], p.cream);
  plant(g, p, 1.9, -.65, .4);
  const plaque = p.own(new T.MeshBasicMaterial({ map: labelTexture(p, [{ text: name, size: 42 }, { text: role, size: 25, color: '#cbb77d' }]), toneMapped: false }));
  box(g, p, [2.7, .55, .025], [0, .85, .99], plaque);
  chair(g, p, .55, -1.25);
  const hit = box(g, p, [4.7, 2.7, 3.8], [0, 1.2, -.4], p.own(new T.MeshBasicMaterial({ visible: false })));
  hit.userData = { agentId }; return { group: g, hit, screenMaterial };
}
export function conference(parent: T.Object3D, p: Palette) {
  const table = new T.Mesh(p.cylinder, p.wood); table.scale.set(3.3, .18, 2); table.position.set(2.5, 1.3, 0); parent.add(table);
  box(parent, p, [.5, 1.2, .5], [2.5, .6, 0], p.dark);
  for (const [x, z] of [[0, -2], [2.5, -2.7], [5, -2], [0, 2], [2.5, 2.7], [5, 2]]) chair(parent, p, x, z);
  plant(parent, p, 8.5, -4.5, 1.5);
}
export function bookcase(parent: T.Object3D, p: Palette, x: number) {
  box(parent, p, [4.3, 2.5, .55], [x, 1.5, -5.45], p.wood);
  for (let j = 0; j < 3; j++) {
    box(parent, p, [4.2, .08, .65], [x, .5 + j * .85, -5.35], p.brass);
    for (let i = 0; i < 13; i++) box(parent, p, [.14 + i % 3 * .035, .5 + i % 4 * .04, .3], [x - 1.8 + i * .28, .85 + j * .85, -5.05], i % 3 === 0 ? p.brass : i % 2 === 0 ? p.cream : p.dark);
  }
}
