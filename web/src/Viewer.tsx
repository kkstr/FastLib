import { useEffect, useRef } from 'react'
import * as THREE from 'three'
import { OrbitControls } from 'three/examples/jsm/controls/OrbitControls.js'
import type { PreviewMesh } from './api'

// Standard views, named and aimed as in SOLIDWORKS (Y up). The direction is from the part to the eye.
const VIEWS = [
  ['Front', new THREE.Vector3(0, 0, 1)],
  ['Top', new THREE.Vector3(0, 1, 0.0001)], // a hair off, so the orbit still knows which way is up
  ['Right', new THREE.Vector3(1, 0, 0)],
  ['Isometric', new THREE.Vector3(1, 1, 1)],
] as const

type Scene = {
  camera: THREE.PerspectiveCamera
  controls: OrbitControls
  scene: THREE.Scene
  part: THREE.Group | null
  fit: (direction?: THREE.Vector3) => void
}

/** The X, Y, Z arrows in the corner, red, green and blue as in SOLIDWORKS. */
function triad() {
  const scene = new THREE.Scene()
  const axes: [string, THREE.Vector3, string][] = [
    ['X', new THREE.Vector3(1, 0, 0), '#c8102e'],
    ['Y', new THREE.Vector3(0, 1, 0), '#1a8a2e'],
    ['Z', new THREE.Vector3(0, 0, 1), '#1f4fbf'],
  ]
  for (const [name, direction, colour] of axes) {
    scene.add(new THREE.ArrowHelper(direction, new THREE.Vector3(), 1, colour, 0.28, 0.16))
    const canvas = document.createElement('canvas')
    canvas.width = canvas.height = 64
    const draw = canvas.getContext('2d')!
    draw.fillStyle = colour
    draw.font = 'bold 44px "Segoe UI", sans-serif'
    draw.textAlign = 'center'
    draw.textBaseline = 'middle'
    draw.fillText(name, 32, 34)
    const label = new THREE.Sprite(new THREE.SpriteMaterial({ map: new THREE.CanvasTexture(canvas), depthTest: false }))
    label.position.copy(direction).multiplyScalar(1.3)
    label.scale.setScalar(0.5)
    scene.add(label)
  }
  return scene
}

/** 3D view of a part mesh (mm, model axes). The scene is created once; only the geometry changes. */
export function Viewer({ mesh }: { mesh: PreviewMesh | null }) {
  const host = useRef<HTMLDivElement>(null)
  const state = useRef<Scene | null>(null)

  useEffect(() => {
    const el = host.current
    if (!el) return
    const renderer = new THREE.WebGLRenderer({ antialias: true, alpha: true })
    renderer.setPixelRatio(window.devicePixelRatio)
    renderer.autoClear = false
    el.appendChild(renderer.domElement)

    const scene = new THREE.Scene()
    scene.add(new THREE.HemisphereLight(0xffffff, 0x8890a0, 2.2))

    const camera = new THREE.PerspectiveCamera(30, 1, 0.1, 10000)
    camera.position.set(1, 1, 1).multiplyScalar(60)
    const sun = new THREE.DirectionalLight(0xffffff, 1.4)
    sun.position.set(0.4, 0.6, 1) // fixed to the eye, so every view is lit
    camera.add(sun)
    scene.add(camera)

    const controls = new OrbitControls(camera, renderer.domElement)
    controls.enableDamping = true

    const corner = triad()
    const cornerCamera = new THREE.OrthographicCamera(-1.7, 1.7, 1.7, -1.7, 0.1, 20)

    let width = 0
    let height = 0
    const resize = () => {
      width = el.clientWidth
      height = el.clientHeight
      renderer.setSize(width, height, false)
      camera.aspect = width / Math.max(height, 1)
      camera.updateProjectionMatrix()
    }
    const observer = new ResizeObserver(resize)
    observer.observe(el)
    resize()

    let frame = 0
    const loop = () => {
      controls.update()
      renderer.setViewport(0, 0, width, height)
      renderer.clear()
      renderer.render(scene, camera)

      cornerCamera.position.copy(camera.position).sub(controls.target).setLength(5)
      cornerCamera.up.copy(camera.up)
      cornerCamera.lookAt(0, 0, 0)
      renderer.clearDepth()
      renderer.setViewport(4, 4, 90, 90)
      renderer.render(corner, cornerCamera)
      frame = requestAnimationFrame(loop)
    }
    loop()

    // Frame the part, keeping the current viewing direction unless a named view is asked for
    const fit = (direction?: THREE.Vector3) => {
      const part = state.current?.part
      if (!part) return
      const sphere = new THREE.Box3().setFromObject(part).getBoundingSphere(new THREE.Sphere())
      const half = (camera.fov * Math.PI) / 360
      const narrow = Math.min(1, camera.aspect)
      const distance = (sphere.radius / Math.sin(half) / narrow) * 1.15
      const from = (direction ?? camera.position.clone().sub(controls.target)).clone().normalize()
      controls.target.copy(sphere.center)
      camera.position.copy(sphere.center).addScaledVector(from, distance)
      camera.near = distance / 100
      camera.far = distance * 100
      camera.updateProjectionMatrix()
    }

    state.current = { camera, controls, scene, part: null, fit }
    return () => {
      cancelAnimationFrame(frame)
      observer.disconnect()
      controls.dispose()
      renderer.dispose()
      el.removeChild(renderer.domElement)
      state.current = null
    }
  }, [])

  useEffect(() => {
    const s = state.current
    if (!s) return
    if (s.part) {
      s.scene.remove(s.part)
      s.part.traverse((o) => {
        if (o instanceof THREE.Mesh || o instanceof THREE.LineSegments) {
          o.geometry.dispose()
          ;(o.material as THREE.Material).dispose()
        }
      })
      s.part = null
    }
    if (!mesh || mesh.indices.length === 0) return

    const geometry = new THREE.BufferGeometry()
    geometry.setAttribute('position', new THREE.Float32BufferAttribute(mesh.positions, 3))
    geometry.setIndex(mesh.indices)
    geometry.computeVertexNormals()

    // Shaded with edges, in the default part grey
    const material = new THREE.MeshStandardMaterial({
      color: 0xaab4c2,
      metalness: 0.15,
      roughness: 0.55,
      side: THREE.DoubleSide,
      polygonOffset: true,
      polygonOffsetFactor: 1,
      polygonOffsetUnits: 1,
    })
    const edges = new THREE.LineSegments(new THREE.EdgesGeometry(geometry, 25), new THREE.LineBasicMaterial({ color: 0x1c2330 }))
    s.part = new THREE.Group().add(new THREE.Mesh(geometry, material), edges)
    s.scene.add(s.part)
    s.fit()
  }, [mesh])

  return (
    <div className="viewport">
      <div ref={host} className="viewer" />
      <div className="view-tools" role="toolbar" aria-label="View">
        <button type="button" onClick={() => state.current?.fit()}>Zoom to fit</button>
        {VIEWS.map(([name, direction]) => (
          <button key={name} type="button" onClick={() => state.current?.fit(direction)}>{name}</button>
        ))}
      </div>
    </div>
  )
}
