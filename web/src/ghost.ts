import {
  BufferGeometry,
  CapsuleGeometry,
  ConeGeometry,
  Group,
  Mesh,
  MeshBasicMaterial,
  MeshStandardMaterial,
  SphereGeometry,
} from 'three';

export interface Ghost {
  root: Group;
  body: Group;
  material: MeshStandardMaterial;
}

export function createGhost(): Ghost {
  const material = new MeshStandardMaterial({
    color: 0xcfeedd,
    emissive: 0x4fa87a,
    emissiveIntensity: 0.35,
    transparent: true,
    opacity: 0.8,
    roughness: 0.6,
    depthWrite: false,
  });
  const pit = new MeshBasicMaterial({ color: 0x000000 });

  const body = new Group();
  const torso = new Mesh(new CapsuleGeometry(0.4, 0.8, 2, 8), material);
  torso.position.y = 0.8;
  const hood = new Mesh(new ConeGeometry(0.42, 0.6, 8, 1), material);
  hood.position.y = 1.95;
  body.add(torso, hood);

  const eyeGeo = new SphereGeometry(0.07, 5, 3);
  for (const x of [-0.14, 0.14]) {
    const eye = new Mesh(eyeGeo, pit);
    eye.position.set(x, 1.6, 0.34);
    body.add(eye);
  }

  const root = new Group();
  root.add(body);
  return { root, body, material };
}

/** Walk in place: a bob and a lean, procedural. t in seconds. */
export function animateGhost(g: Ghost, t: number): void {
  const step = t * 6;
  g.body.position.y = Math.abs(Math.sin(step)) * 0.12;
  g.body.rotation.x = 0.12 + Math.sin(step) * 0.05;
  g.body.rotation.z = Math.sin(step * 0.5) * 0.08;
}

export function triangleCount(root: Group): number {
  let n = 0;
  root.traverse((o) => {
    const geo = (o as Mesh).geometry as BufferGeometry | undefined;
    if (!geo) return;
    n += geo.index ? geo.index.count / 3 : geo.attributes.position.count / 3;
  });
  return n;
}
