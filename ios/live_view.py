# SPDX-License-Identifier: GPL-3.0-or-later
"""Native stdio adapter for the pinned pymobiledevice3 11.55.0 stream.

No HTTP server. One BAV session owns the device media stream. Decode every
HEVC access unit, but keep only the latest rendered frame when the UI is slow.
"""
import asyncio
import base64
import contextlib
import io
import json
import sys
import threading
import time

import av
from PIL import Image
from pymobiledevice3.remote.core_device.screen_stream import ScreenStreamServer, _SubState
from pymobiledevice3.remote.core_device.display_service import DisplayService
from pymobiledevice3.remote.core_device.pasteboard_service import read_pasteboard


def validate_command(command, read_only):
    if not isinstance(command, dict):
        raise ValueError('Invalid command')
    op = command.get('op')
    if op == 'stop':
        return op
    if read_only:
        raise ValueError('Solo lectura')
    if op == 'touch':
        if command.get('type') not in ('contact', 'release'):
            raise ValueError('Invalid contact')
        if any(type(command.get(k)) is not int or not 0 <= command[k] <= 65535 for k in ('x', 'y')):
            raise ValueError('Invalid coordinate')
    elif op == 'key':
        usages = command.get('usages')
        if not isinstance(usages, list) or len(usages) > 16 or any(type(x) is not int or not 0 <= x <= 231 for x in usages):
            raise ValueError('Invalid keys')
    elif op == 'paste':
        if not isinstance(command.get('text'), str) or len(command['text'].encode('utf-8')) > 65536:
            raise ValueError('Texto demasiado largo (máximo 64 KiB)')
    elif op not in ('copy', 'home', 'release'):
        raise ValueError('Invalid operation')
    return op


def annex_b(payload):
    output = bytearray()
    while payload:
        if len(payload) < 4:
            raise ValueError('Truncated HEVC length')
        size = int.from_bytes(payload[:4], 'big')
        if size <= 0 or size > len(payload) - 4:
            raise ValueError('Truncated HEVC NAL')
        output.extend(b'\x00\x00\x00\x01' + payload[4:4 + size])
        payload = payload[4 + size:]
    return bytes(output)


def touch_path(previous, current):
    """Bridge coalesced Windows mouse moves without teleporting a finger."""
    if previous is None:
        return [current]
    dx, dy = current[0] - previous[0], current[1] - previous[1]
    steps = min(12, max(1, (max(abs(dx), abs(dy)) + 4095) // 4096))
    return [(round(previous[0] + dx * i / steps), round(previous[1] + dy * i / steps))
            for i in range(1, steps + 1)]


class Decoder:
    def __init__(self):
        self.codec = None
        self.last_frame = 0.0

    def decode(self, message, headers, size, rotation):
        kind = message[4]
        if kind == 3:
            self.codec = None
            return None
        if kind not in (0, 1, 2):
            return None
        if self.codec is None or kind == 2:
            self.codec = av.CodecContext.create('hevc', 'r')
            self.codec.thread_count = 2
        data = annex_b(message[5:])
        if kind in (0, 2):
            data = b''.join(b'\x00\x00\x00\x01' + h for h in headers if h) + data
        frames = self.codec.decode(av.Packet(data))
        if not frames or time.monotonic() - self.last_frame < 1 / 30:
            return None
        self.last_frame = time.monotonic()
        frame = frames[-1]
        if frame.width > 8192 or frame.height > 8192:
            raise ValueError('Frame exceeds supported bounds')
        scale = min(1, 1600 / max(frame.width, frame.height))
        # Downscale in FFmpeg before RGB/Pillow conversion, avoiding a full-size
        # phone framebuffer conversion for each displayed image.
        image = frame.reformat(width=max(2, int(frame.width * scale) // 2 * 2),
                               height=max(2, int(frame.height * scale) // 2 * 2),
                               format='rgb24', interpolation='FAST_BILINEAR').to_image()
        effective = 0
        if size:
            w, h = size
            # Encoders can deliver already-oriented frames. Only rotate native orientation.
            if (image.width > image.height) == (w > h):
                scale = min(1, image.width / w)
                image = image.crop((0, 0, min(image.width, round(w * scale)), min(image.height, round(h * scale))))
                effective = rotation
        if effective:
            image = image.rotate(-effective, expand=True)
        image.thumbnail((1600, 1600), Image.Resampling.BILINEAR)
        out = io.BytesIO()
        image.save(out, 'JPEG', quality=82)
        return dict(kind='frame', live=True, rotation=effective,
                    data=base64.b64encode(out.getvalue()).decode('ascii'))


async def live_view(rsd, read_only, emit):
    server = ScreenStreamServer(rsd, audio_default_on=False, ltrp_enabled=False)
    packets = asyncio.Queue(maxsize=24)
    state = _SubState()
    state.mark_needs_key(asyncio.get_running_loop().time())
    state.reset_on_key = True
    server._subscribers[packets] = state
    commands = asyncio.Queue(maxsize=128)
    rendered = asyncio.Queue(maxsize=1)
    stopped = asyncio.Event()
    loop = asyncio.get_running_loop()
    tasks = []

    def enqueue(command):
        if stopped.is_set():
            return
        try:
            commands.put_nowait(command)
        except asyncio.QueueFull:
            stopped.set()  # never lose a key/contact release and continue running

    def read_input():
        try:
            while True:
                line = sys.stdin.readline(400000)
                if not line or not line.endswith('\n'):
                    break
                try:
                    command = json.loads(line)
                except ValueError:
                    break
                loop.call_soon_threadsafe(enqueue, command)
        finally:
            with contextlib.suppress(RuntimeError):
                loop.call_soon_threadsafe(stopped.set)

    async def keys(usages):
        status, _ = await server._handle_key(json.dumps(dict(usages=usages)).encode())
        if status != 200:
            raise RuntimeError('Keyboard rejected')

    async def chord(usage):
        try:
            # iOS dispatches bitmap usages in numeric order. Establish Command
            # first; one combined report can type 'v' before its modifier lands.
            await keys([227])
            await asyncio.sleep(.06)
            await keys([227, usage])  # iOS Command+C / Command+V
            await asyncio.sleep(.06)
            await keys([227])
        finally:
            await keys([])

    async def inputs():
        contact_point = None
        while True:
            command = await commands.get()
            try:
                op = validate_command(command, read_only)
                if op == 'stop':
                    stopped.set()
                    return
                async with asyncio.timeout(12):
                    if op == 'touch':
                        if command['type'] == 'contact':
                            target = (command['x'], command['y'])
                            for x, y in touch_path(contact_point, target):
                                await server._handle_touch(json.dumps(dict(type='contact', x=x, y=y)).encode())
                                await asyncio.sleep(.02)
                            contact_point = target
                        else:
                            await server._handle_touch(json.dumps(command).encode())
                            contact_point = None
                    elif op == 'key':
                        await keys(command['usages'])
                    elif op == 'home':
                        await server._handle_button(b'{"name":"home"}')
                    elif op == 'release':
                        contact_point = None
                        if server._uhs is not None:
                            await server._handle_touch(b'{"type":"release","x":0,"y":0}')
                            await keys([])
                    elif op == 'paste':
                        await server._clipboard_set(text=command['text'])
                        await chord(25)
                        emit(kind='ack', message='Texto enviado al campo activo del iPhone')
                    elif op == 'copy':
                        await chord(6)
                        await asyncio.sleep(.25)
                        _, content = await read_pasteboard(rsd)
                        text = content.text
                        if text is None or len(text.encode('utf-8')) > 65536:
                            raise ValueError('Sin texto compatible en el portapapeles del iPhone')
                        emit(kind='clipboard', id=command.get('id'), text=text)
            except Exception:
                emit(kind='input_error', message='No se completó la acción. Comprueba el campo activo y que el iPhone esté desbloqueado.')

    async def video():
        decoder = Decoder()
        while True:
            message = await asyncio.wait_for(packets.get(), 30)
            try:
                frame = await asyncio.to_thread(decoder.decode, message,
                    (server._vps_nal, server._sps_nal, server._pps_nal), server._display_size, server._display_rotation)
            except av.error.InvalidDataError:
                decoder.codec = None
                state.mark_needs_key(loop.time())
                server._request_recovery_idr(reason='native-decoder')
                continue
            if frame:
                if rendered.full():
                    rendered.get_nowait()
                rendered.put_nowait(frame)

    async def writer():
        while True:
            frame = await rendered.get()
            await asyncio.to_thread(emit, **frame)

    threading.Thread(target=read_input, daemon=True).start()
    try:
        await asyncio.wait_for(server._resolve_display(), 15)
        await asyncio.wait_for(server._ensure_fresh_stream(), 25)
        emit(kind='ready', control=not read_only, message='iPhone · vídeo en directo' + (' · solo lectura' if read_only else ' · control activo'))
        tasks = [asyncio.create_task(coro) for coro in (inputs(), video(), writer(),
            server._stall_watchdog(), server._decoder_refresh_loop(), server._display_monitor_loop())]
        stop_task = asyncio.create_task(stopped.wait())
        tasks.append(stop_task)
        done, _ = await asyncio.wait(tasks, return_when=asyncio.FIRST_COMPLETED)
        for task in done:
            task.result()
    finally:
        stopped.set()
        for task in tasks:
            task.cancel()
        await asyncio.gather(*tasks, return_exceptions=True)
        if server._uhs is not None:
            with contextlib.suppress(Exception):
                async with asyncio.timeout(2):
                    await server._handle_touch(b'{"type":"release","x":0,"y":0}')
                    await keys([])
        for cleanup in (server._stop_hid, server._stop_active_stream,
                        lambda: DisplayService.stop_all_streams(rsd)):
            with contextlib.suppress(Exception):
                await asyncio.wait_for(cleanup(), 6)
        if server._hid_worker_task:
            server._hid_worker_task.cancel()
            await asyncio.gather(server._hid_worker_task, return_exceptions=True)
