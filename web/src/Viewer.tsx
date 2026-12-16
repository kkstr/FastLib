import { useEffect, useRef } from 'react'
import * as THREE from 'three'
import { OrbitControls } from 'three/examples/jsm/controls/OrbitControls.js'
import type { PreviewMesh } from './api'

type Scene = {
  renderer: THREE.WebGLRenderer
  scene: THREE.Scene
  camera: THREE.PerspectiveCamera
  controls: OrbitControls
  mesh: THREE.Mesh | null
}

/** 3D view of a part mesh (mm, model Z up). The scene is created once; only the geometry changes. */
export function Viewer({ mesh }: { mesh: PreviewMesh | null }) {
  const host = useRef<HTMLDivElement>(null)
  const state = useRef<Scene | null>(null)

  useEffect(() => {
    const el = host.current
    if (!el) return
    const renderer = new THREE.WebGLRenderer({ antialias: true, alpha: true })
    renderer.setPixelRatio(window.devicePixelRatio)
    el.appendChild(renderer.domElement)

    const scene = new THREE.Scene()
    scene.add(new THREE.HemisphereLight(0xffffff, 0x445566, 1.6))
    const sun = new THREE.DirectionalLight(0xffffff, 1.8)
    sun.position.set(1, -2, 3)
    scene.add(sun)

    const camera = new THREE.PerspectiveCamera(35, 1, 0.1, 10000)
    camera.up.set(0, 0, 1) // part axis = model Z
    const controls = new OrbitControls(camera, renderer.domElement)
    controls.enableDamping = true

    const resize = () => {
      const w = el.clientWidth
      const h = el.clientHeight
      renderer.setSize(w, h, false)
      camera.aspect = w / Math.max(h, 1)
      camera.updateProjectionMatrix()
    }
    const observer = new ResizeObserver(resize)
    observer.observe(el)
    resize()

    let frame = 0
    const loop = () => {
      controls.update()
      renderer.render(scene, camera)
      frame = requestAnimationFrame(loop)
    }
    loop()

    state.current = { renderer, scene, camera, controls, mesh: null }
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
    if (s.mesh) {
      s.scene.remove(s.mesh)
      s.mesh.geometry.dispose()
      ;(s.mesh.material as THREE.Material).dispose()
      s.mesh = null
    }
    if (!mesh || mesh.indices.length === 0) return

    const geometry = new THREE.BufferGeometry()
    geometry.setAttribute('position', new THREE.Float32BufferAttribute(mesh.positions, 3))
    geometry.setIndex(mesh.indices)
    geometry.computeVertexNormals()
    geometry.computeBoundingSphere()
    const material = new THREE.MeshStandardMaterial({ color: 0xa9b0b8, metalness: 0.55, roughness: 0.4, side: THREE.DoubleSide })
    s.mesh = new THREE.Mesh(geometry, material)
    s.scene.add(s.mesh)

    // Fit: isometric-ish view of the bounding sphere
    const sphere = geometry.boundingSphere!
    const distance = sphere.radius / Math.sin((s.camera.fov * Math.PI) / 360) * 1.15
    const dir = new THREE.Vector3(1, -1, 0.8).normalize()
    s.controls.target.copy(sphere.center)
    s.camera.position.copy(sphere.center).addScaledVector(dir, distance)
    s.camera.near = distance / 100
    s.camera.far = distance * 100
    s.camera.updateProjectionMatrix()
  }, [mesh])

  return <div ref={host} className="viewer" />
}
