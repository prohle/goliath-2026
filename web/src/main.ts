import {
  AmbientLight,
  Color,
  DirectionalLight,
  Fog,
  Mesh,
  MeshStandardMaterial,
  PerspectiveCamera,
  PlaneGeometry,
  PointLight,
  Scene,
  WebGLRenderer,
} from 'three';
import { animateGhost, createGhost } from './ghost';

const canvas = document.getElementById('c') as HTMLCanvasElement;
const renderer = new WebGLRenderer({ canvas, antialias: true });
renderer.setPixelRatio(Math.min(window.devicePixelRatio, 2));

const scene = new Scene();
scene.background = new Color(0x05070a);
scene.fog = new Fog(0x05070a, 6, 22);

const camera = new PerspectiveCamera(55, 1, 0.1, 60);
camera.position.set(0, 1.8, 5);
camera.lookAt(0, 1.2, 0);

const ground = new Mesh(
  new PlaneGeometry(80, 80),
  new MeshStandardMaterial({ color: 0x10151a, roughness: 1 }),
);
ground.rotation.x = -Math.PI / 2;
scene.add(ground);

scene.add(new AmbientLight(0x223040, 0.6));
const key = new DirectionalLight(0xa8c4ff, 1.2);
key.position.set(3, 6, 4);
scene.add(key);
const glow = new PointLight(0x66ffaa, 8, 8);
glow.position.set(0, 2.6, 1.5);
scene.add(glow);

const ghost = createGhost();
scene.add(ghost.root);

function resize(): void {
  const w = window.innerWidth;
  const h = window.innerHeight;
  renderer.setSize(w, h, false);
  camera.aspect = w / h;
  camera.updateProjectionMatrix();
}
window.addEventListener('resize', resize);
resize();

renderer.setAnimationLoop((ms: number) => {
  animateGhost(ghost, ms / 1000);
  renderer.render(scene, camera);
});
