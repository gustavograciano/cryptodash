import * as T from 'three';
import { box, type Palette } from './materials';

// The district shares the office's world coordinates, ground and perspective.
// Geometry and window textures are local and deterministic; no street photographs.
export function cityscape(parent: T.Group, p: Palette) {
  let seed = 94137;
  const random = () => { seed = (Math.imul(seed, 1664525) + 1013904223) >>> 0; return seed / 4294967296; };
  const pavement = p.standard('#263746', .9);
  const roof = p.standard('#1b2c3b', .7, .25);
  const trim = p.standard('#4b6679', .45, .55);
  const roadMark = p.own(new T.MeshBasicMaterial({ color: '#65737c', toneMapped: true }));
  const crown = p.own(new T.MeshBasicMaterial({ color: '#9db7cd', toneMapped: false }));
  const warmCrown = p.own(new T.MeshBasicMaterial({ color: '#b6a17a', toneMapped: false }));
  const facades = Array.from({ length: 5 }, (_, variant) => {
    const surface = document.createElement('canvas'); surface.width = 128; surface.height = 256;
    const glow = document.createElement('canvas'); glow.width = 128; glow.height = 256;
    const a = surface.getContext('2d')!, e = glow.getContext('2d')!;
    a.fillStyle = ['#233c4d', '#1c3545', '#2b3d49', '#20313f', '#293e4b'][variant]; a.fillRect(0, 0, 128, 256);
    e.fillStyle = '#000'; e.fillRect(0, 0, 128, 256);
    for (let row = 0; row < 8; row++) for (let col = 0; col < 4; col++) {
      const lit = random() > .45, warm = random() > .3;
      a.fillStyle = lit ? warm ? '#9b967f' : '#708c9e' : '#091c29';
      a.fillRect(col * 32 + 5, row * 32 + 6, 22, 19);
      if (lit) { e.fillStyle = warm ? '#bca174' : '#6c9db6'; e.fillRect(col * 32 + 6, row * 32 + 7, 20, 17); }
      a.fillStyle = '#122836'; a.fillRect(col * 32 + 15, row * 32 + 6, 2, 19);
    }
    const texture = (canvas: HTMLCanvasElement) => {
      const map = p.own(new T.CanvasTexture(canvas)); map.colorSpace = T.SRGBColorSpace;
      map.wrapS = map.wrapT = T.RepeatWrapping; map.anisotropy = 2; return map;
    };
    return p.own(new T.MeshStandardMaterial({ map: texture(surface), color: '#7895aa',
      emissiveMap: texture(glow), emissive: '#ffffff', emissiveIntensity: .65, roughness: .48, metalness: .3 }));
  });

  box(parent, p, [540, .2, 480], [0, -.86, -145], p.road);
  // A continuous avenue joins the tower's existing frontage to the city blocks.
  for (let x = -260; x <= 260; x += 12) box(parent, p, [5.5, .015, .16], [x, -.74, 22], roadMark);
  for (const x of [-34, 34]) {
    box(parent, p, [1.5, .18, 430], [x, -.65, -145], pavement);
    for (let z = -345; z < 55; z += 13) box(parent, p, [.15, .015, 5.5], [x + (x < 0 ? -6 : 6), -.73, z], roadMark);
  }

  function building(x: number, z: number, width: number, depth: number, height: number, variant: number) {
    const base = -.64;
    box(parent, p, [width + 5, .28, depth + 5], [x, base, z], pavement);
    const geometry = p.own(new T.BoxGeometry(width, height, depth));
    const uv = geometry.getAttribute('uv');
    // Four windows across and eight floors per texture tile, at consistent scale.
    for (let face = 0; face < 6; face++) for (let corner = 0; corner < 4; corner++) {
      const i = face * 4 + corner;
      const faceWidth = face < 2 ? depth : width;
      uv.setXY(i, uv.getX(i) * Math.max(1, faceWidth / 7), uv.getY(i) * height / 26);
    }
    const body = new T.Mesh(geometry, facades[variant % facades.length]); body.position.set(x, base + height / 2, z); parent.add(body);
    box(parent, p, [width + .35, .45, depth + .35], [x, base + height + .2, z], roof);
    box(parent, p, [width + .4, .12, .12], [x, base + height + .47, z + depth / 2], variant % 3 ? crown : warmCrown);
    if (height > 65) {
      const top = height * .1;
      box(parent, p, [width * .52, top, depth * .56], [x, base + height + top / 2 + .4, z], roof);
      box(parent, p, [width * .55, .15, depth * .59], [x, base + height + top + .4, z], trim);
    } else {
      for (const side of [-1, 1]) box(parent, p, [width * .2, 1.5, depth * .23], [x + side * width * .23, base + height + 1, z], roof);
    }
    if (variant % 4 === 0) box(parent, p, [.17, height + 1, .17], [x - width / 2 - .08, base + height / 2, z + depth / 2], trim);
  }

  // Leave the foreground and central lot clear so every office floor stays visible.
  for (let row = 0; row < 7; row++) for (let col = -5; col <= 5; col++) {
    if (row === 0 && Math.abs(col) < 2) continue;
    const x = col * 39 + (random() - .5) * 9;
    const z = -45 - row * 43 + (random() - .5) * 7;
    const height = row < 2 ? 25 + random() * 43 : 35 + random() * 87;
    building(x, z, 12 + random() * 11, 13 + random() * 10, height, col + row * 11 + 55);
  }
  for (const side of [-1, 1]) for (let i = 0; i < 3; i++) {
    building(side * (62 + i * 40), -8, 16 + random() * 7, 16, 25 + random() * 22, i + 2);
  }
}
