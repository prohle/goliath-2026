import { BufferGeometry, InstancedMesh, Matrix4, Mesh, MeshBasicMaterial, Object3D, type Material } from 'three';
import { mergeGeometries } from 'three/examples/jsm/utils/BufferGeometryUtils.js';
import { createGhost } from './ghost';

export const HORDE_CAPACITY = 512;

/**
 * The whole horde in two draw calls: one InstancedMesh for the body (torso + hood merged)
 * and one for the eyes. Both share the per-ghost matrices.
 */
export function createHordeMeshes(): { body: InstancedMesh; eyes: InstancedMesh } {
  const proto = createGhost();
  proto.root.updateMatrixWorld(true);
  const bodyGeos: BufferGeometry[] = [];
  const eyeGeos: BufferGeometry[] = [];
  proto.root.traverse((o) => {
    const m = o as Mesh;
    if (!m.isMesh) return;
    const g = m.geometry.clone().applyMatrix4(m.matrixWorld);
    (m.material === proto.material ? bodyGeos : eyeGeos).push(g);
  });
  const eyeMat = new MeshBasicMaterial({ color: 0x000000 });
  const body = new InstancedMesh(mergeGeometries(bodyGeos)!, proto.material as Material, HORDE_CAPACITY);
  const eyes = new InstancedMesh(mergeGeometries(eyeGeos)!, eyeMat, HORDE_CAPACITY);
  for (const m of [body, eyes]) {
    m.count = 0;
    m.frustumCulled = false;
  }
  return { body, eyes };
}

const dummy = new Object3D();
dummy.rotation.order = 'YXZ';
export const tmpMatrix = new Matrix4();

/** Compose one ghost's matrix: facing yaw, walk bob and lean (same as animateGhost), squash. */
export function ghostMatrix(
  x: number,
  z: number,
  yaw: number,
  t: number,
  idle: boolean,
  sx: number,
  sy: number,
  sz: number,
): Matrix4 {
  const step = t * 6;
  dummy.position.set(x, Math.abs(Math.sin(step)) * 0.12 * sy, z);
  dummy.rotation.set(idle ? 0.05 : 0.12 + Math.sin(step) * 0.05, yaw, Math.sin(step * 0.5) * 0.08);
  dummy.scale.set(sx, sy, sz);
  dummy.updateMatrix();
  return dummy.matrix;
}
