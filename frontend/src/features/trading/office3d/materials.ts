import * as T from 'three';
import { RoomEnvironment } from 'three/addons/environments/RoomEnvironment.js';

export function createPalette(renderer: T.WebGLRenderer) {
  const resources: (T.Material | T.Texture | T.BufferGeometry | T.WebGLRenderTarget)[] = [];
  const own = <A extends T.Material | T.Texture | T.BufferGeometry | T.WebGLRenderTarget>(item: A): A => { resources.push(item); return item; };
  const release = (item: T.Material | T.Texture) => { const index = resources.indexOf(item); if (index >= 0) resources.splice(index, 1); item.dispose(); };
  const standard = (color: string, roughness = .6, metalness = 0) => own(new T.MeshStandardMaterial({ color, roughness, metalness }));
  function grain(kind: 'wood' | 'stone' | 'carpet') {
    const canvas = document.createElement('canvas'); canvas.width = canvas.height = 256;
    const ctx = canvas.getContext('2d')!; let seed = 43;
    const random = () => { seed = (seed * 1664525 + 1013904223) >>> 0; return seed / 4294967296; };
    ctx.fillStyle = kind === 'wood' ? '#713e25' : kind === 'stone' ? '#c6c0ad' : '#173f3c'; ctx.fillRect(0, 0, 256, 256);
    for (let i = 0; i < 2600; i++) {
      const n = random(); ctx.strokeStyle = `rgba(${kind === 'wood' ? '33,14,6' : '255,255,255'},${n * (kind === 'wood' ? .2 : .1)})`;
      const x = random() * 256, y = random() * 256;
      ctx.beginPath(); ctx.moveTo(x, y); ctx.lineTo(kind === 'wood' ? x + 150 * random() : x + 2, y + (kind === 'wood' ? 2 : 1)); ctx.stroke();
    }
    if (kind === 'stone') { ctx.strokeStyle = '#aaa594'; ctx.lineWidth = 1; for (let y = 0; y < 256; y += 64) { ctx.beginPath(); ctx.moveTo(0, y); ctx.lineTo(256, y); ctx.stroke(); } }
    const texture = own(new T.CanvasTexture(canvas)); texture.colorSpace = T.SRGBColorSpace; texture.wrapS = texture.wrapT = T.RepeatWrapping;
    texture.repeat.set(kind === 'wood' ? 2 : 4, kind === 'wood' ? 1 : 3); texture.anisotropy = Math.min(4, renderer.capabilities.getMaxAnisotropy()); return texture;
  }
  const wood = own(new T.MeshPhysicalMaterial({ color: '#a87344', map: grain('wood'), roughness: .28, clearcoat: .65, clearcoatRoughness: .3 }));
  const floor = own(new T.MeshStandardMaterial({ color: '#e6d7bd', map: grain('stone'), roughness: .46 }));
  const carpet = own(new T.MeshStandardMaterial({ color: '#7faaaa', map: grain('carpet'), roughness: .95 }));
  const palette = {
    wood, floor, carpet,
    brass: standard('#be9b58', .28, .75), dark: standard('#101b21', .42, .4), cream: standard('#b4a18a', .78), wall: standard('#a38c6b', .82),
    leather: standard('#3a2018', .42), silver: standard('#bdc7c3', .3, .82), leaves: standard('#214c32', .85), pot: standard('#79664b', .7),
    black: standard('#050b10', .25, .25), concrete: standard('#46504c', .9), road: standard('#19242d', .86),
    glass: own(new T.MeshPhysicalMaterial({ color: '#a2c9d8', transparent: true, opacity: .14, roughness: .12, metalness: .2, side: T.DoubleSide, depthWrite: false })),
    light: own(new T.MeshBasicMaterial({ color: new T.Color('#ffe2a1').multiplyScalar(1.7), toneMapped: false })),
    cyan: own(new T.MeshBasicMaterial({ color: '#78f2e2', toneMapped: false })),
    pool: own(new T.MeshPhysicalMaterial({ color: '#247f9c', roughness: .16, metalness: .45, clearcoat: 1 })),
    box: own(new T.BoxGeometry(1, 1, 1)), sphere: own(new T.SphereGeometry(1, 12, 8)),
    cylinder: own(new T.CylinderGeometry(1, 1, 1, 12)),
  };
  const pmrem = new T.PMREMGenerator(renderer); const environment = new RoomEnvironment();
  const env = own(pmrem.fromScene(environment, .05)); environment.dispose(); pmrem.dispose();
  return { ...palette, own, release, standard, environment: env.texture, dispose: () => resources.forEach(r => r.dispose()) };
}
export type Palette = ReturnType<typeof createPalette>;

export function box(parent: T.Object3D, p: Palette, size: number[], position: number[], material: T.Material, shadow = false) {
  const mesh = new T.Mesh(p.box, material); mesh.scale.set(size[0], size[1], size[2]); mesh.position.set(position[0], position[1], position[2]);
  mesh.castShadow = shadow; mesh.receiveShadow = true; parent.add(mesh); return mesh;
}
export function labelTexture(p: Palette, lines: { text: string; color?: string; size?: number }[], background = '#0c1c23', width = 768, height = 256) {
  const canvas = document.createElement('canvas'); canvas.width = width; canvas.height = height; const c = canvas.getContext('2d')!;
  c.fillStyle = background; c.fillRect(0, 0, width, height);
  lines.forEach((line, i) => { c.fillStyle = line.color ?? '#e5e6db'; c.font = `${line.size ?? 28}px Bahnschrift, Arial, sans-serif`; c.fillText(line.text, 28, 52 + i * 56, width - 56); });
  const texture = p.own(new T.CanvasTexture(canvas)); texture.colorSpace = T.SRGBColorSpace; return texture;
}
