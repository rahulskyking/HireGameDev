// Landing hero: small blocks fly in and build a game controller. Plain WebGL, no library.
(() => {
  const stage = document.querySelector('[data-landing-stage]');
  if (!stage) return;
  const canvas = stage.querySelector('canvas');
  const button = stage.querySelector('[data-landing-motion]');
  const gl = canvas.getContext('webgl', { alpha: true, antialias: true });
  if (!gl) { stage.hidden = true; return; }

  // X = body, D = direction pad, A = action buttons.
  const shape = ['..XXXXXXXXX..', '.XXXXXXXXXXX.', 'XXDXXXXXXAXXX', 'XDDDXXXXAXAXX',
    'XXDXXXXXXAXXX', 'XXXXXXXXXXXXX', 'XXXX.....XXXX', 'XXX.......XXX'];
  const colors = { X: [.545, .361, .965], D: [.18, .063, .396], A: [1, .902, 0] };

  const vertex = `
    attribute vec3 position, normal;
    uniform vec3 offset, view;
    uniform vec2 lens;
    uniform float spin, size, lift, depth;
    varying float light;
    vec3 turnX(vec3 v, float a) { float c = cos(a), s = sin(a); return vec3(v.x, c*v.y - s*v.z, s*v.y + c*v.z); }
    vec3 turnY(vec3 v, float a) { float c = cos(a), s = sin(a); return vec3(c*v.x + s*v.z, v.y, c*v.z - s*v.x); }
    void main() {
      vec3 p = turnY(turnX(position * vec3(.46, .46, .75) * size, spin), spin) + offset;
      p = turnX(turnY(p, view.y), view.x);
      vec3 n = turnX(turnY(turnY(turnX(normal, spin), spin), view.y), view.x);
      light = .6 + .5 * max(0., dot(n, normalize(vec3(-.5, .9, 1.2))));
      p.y += lift; p.z -= depth;
      gl_Position = vec4(p.xy * lens, -1.002 * p.z - .2, -p.z);
    }`;
  const fragment = `
    precision mediump float;
    uniform vec3 color; varying float light;
    void main() { gl_FragColor = vec4(min(color * light, 1.), 1.); }`;

  const program = gl.createProgram();
  for (const [type, source] of [[gl.VERTEX_SHADER, vertex], [gl.FRAGMENT_SHADER, fragment]]) {
    const shader = gl.createShader(type);
    gl.shaderSource(shader, source); gl.compileShader(shader); gl.attachShader(program, shader);
  }
  gl.linkProgram(program);
  if (!gl.getProgramParameter(program, gl.LINK_STATUS)) { stage.hidden = true; return; }
  gl.useProgram(program);
  const at = Object.fromEntries(['offset', 'view', 'lens', 'spin', 'size', 'lift', 'depth', 'color']
    .map(name => [name, gl.getUniformLocation(program, name)]));

  // Unit cube: position + normal for two triangles on each of six faces.
  const data = [];
  for (let axis = 0; axis < 3; axis++) for (const side of [-1, 1])
    for (const [u, v] of [[-1, -1], [1, -1], [1, 1], [-1, -1], [1, 1], [-1, 1]]) {
      const p = [0, 0, 0], n = [0, 0, 0];
      p[axis] = n[axis] = side; p[(axis + 1) % 3] = u; p[(axis + 2) % 3] = v;
      data.push(...p, ...n);
    }
  gl.bindBuffer(gl.ARRAY_BUFFER, gl.createBuffer());
  gl.bufferData(gl.ARRAY_BUFFER, new Float32Array(data), gl.STATIC_DRAW);
  ['position', 'normal'].forEach((name, i) => {
    const slot = gl.getAttribLocation(program, name);
    gl.enableVertexAttribArray(slot);
    gl.vertexAttribPointer(slot, 3, gl.FLOAT, false, 24, i * 12);
  });
  gl.enable(gl.DEPTH_TEST);

  const blocks = [];
  shape.forEach((row, y) => [...row].forEach((kind, x) => {
    if (kind === '.') return;
    const angle = Math.random() * Math.PI * 2, far = 9 + Math.random() * 7;
    blocks.push({
      color: colors[kind], end: [x - 6, 3.5 - y, kind === 'X' ? 0 : .5],
      start: [Math.cos(angle) * far, Math.sin(angle) * far, Math.random() * 14 - 9],
      wait: x * .05 + Math.random() * .5, spin: Math.random() * 5 - 2.5
    });
  }));

  const calm = matchMedia('(prefers-reduced-motion: reduce)');
  let playing = !calm.matches, visible = true, frame = 0, last = 0;
  let time = playing ? 0 : 10, yaw = -.42, pitch = -.38, aimX = 0, aimY = 0, depth = 27;

  function draw() {
    const targetYaw = -.42 + Math.sin(time * .6) * .22 + aimX * .5;
    const targetPitch = -.38 + Math.cos(time * .5) * .07 + aimY * .35;
    yaw += (targetYaw - yaw) * .06; pitch += (targetPitch - pitch) * .06;
    gl.clear(gl.COLOR_BUFFER_BIT | gl.DEPTH_BUFFER_BIT);
    gl.uniform3f(at.view, pitch, yaw, 0);
    gl.uniform1f(at.lift, Math.sin(time * 1.1) * .22);
    gl.uniform1f(at.depth, depth);
    for (const b of blocks) {
      const t = Math.min(1, Math.max(0, (time - b.wait) / 1.4)), ease = 1 - (1 - t) ** 4;
      if (!ease) continue;
      gl.uniform3fv(at.offset, b.end.map((e, i) => b.start[i] + (e - b.start[i]) * ease));
      gl.uniform1f(at.spin, b.spin * (1 - ease));
      gl.uniform1f(at.size, ease);
      gl.uniform3fv(at.color, b.color);
      gl.drawArrays(gl.TRIANGLES, 0, 36);
    }
  }
  function tick(now) {
    frame = 0;
    time += Math.min(.25, (now - last) / 1000); last = now;
    draw(); wake();
  }
  function wake() {
    if (playing && visible && !frame) frame = requestAnimationFrame(tick);
  }
  function resize() {
    const width = stage.clientWidth, height = stage.clientHeight;
    if (!width || !height) return;
    const ratio = Math.min(devicePixelRatio || 1, 2), focal = 3.49;
    canvas.width = width * ratio; canvas.height = height * ratio;
    gl.viewport(0, 0, canvas.width, canvas.height);
    gl.uniform2f(at.lens, focal * height / width, focal);
    depth = Math.max(25, 28 * height / width);
    draw();
  }
  function setPlaying(next) {
    playing = next; button.textContent = playing ? 'Pause animation' : 'Play animation';
    last = performance.now(); wake();
  }

  stage.addEventListener('pointermove', e => {
    const box = stage.getBoundingClientRect();
    aimX = (e.clientX - box.left) / box.width * 2 - 1;
    aimY = (e.clientY - box.top) / box.height * 2 - 1;
  });
  stage.addEventListener('pointerleave', () => { aimX = aimY = 0; });
  button.addEventListener('click', () => setPlaying(!playing));
  calm.addEventListener('change', () => setPlaying(!calm.matches));
  canvas.addEventListener('webglcontextlost', () => { playing = false; stage.hidden = true; });
  new IntersectionObserver(([entry]) => {
    visible = entry.isIntersecting; last = performance.now(); wake();
  }).observe(stage);
  new ResizeObserver(resize).observe(stage);
  button.hidden = false;
  resize(); setPlaying(playing);
})();
