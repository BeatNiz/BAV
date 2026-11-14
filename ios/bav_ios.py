# SPDX-License-Identifier: GPL-3.0-or-later
"""BAV iOS worker. Private stdio protocol; no network control listener.
USB metadata, explicit pairing, screen frames and explicitly requested input.
"""
import argparse
import asyncio
import base64
import contextlib
import io
import json
import logging
import sys
import traceback
import threading

from PIL import Image
from pymobiledevice3 import usbmux
from pymobiledevice3.lockdown import create_using_usbmux
from pymobiledevice3.remote.rsd_tunnel import PreferredRsdTunnel
from pymobiledevice3.services.dvt.instruments.dvt_provider import DvtProvider
from pymobiledevice3.services.dvt.instruments.screenshot import Screenshot


_output_lock = threading.Lock()


def emit(**value):
    with _output_lock:
        print(json.dumps(value, ensure_ascii=True), flush=True)


def error_message(exc):
    name = type(exc).__name__
    if any(s in name for s in ('Pair', 'Trust', 'Password', 'Locked')):
        return 'Desbloquea el iPhone y usa Vincular; acepta Confiar en el propio dispositivo.'
    if 'UserspaceTunnelUnavailable' in name:
        return 'iOS 17.0–17.3 requiere un túnel externo. Usa iOS 17.4 o posterior para el túnel USB integrado.'
    if any(s in name for s in ('Developer', 'Service', 'Image')):
        return 'Captura no disponible. Comprueba modo desarrollador y Developer Disk Image compatible. Consulta Ayuda iPhone.'
    if isinstance(exc, FileNotFoundError):
        return 'Falta un componente del motor iOS. Recompila con Setup-Ios.ps1 y Build.ps1.'
    if isinstance(exc, (ConnectionError, OSError, asyncio.TimeoutError)):
        return 'Sin conexión iOS. Comprueba cable USB, confianza y Apple Mobile Device Service.'
    return 'No se pudo iniciar la captura iOS (' + name + '). Consulta Ayuda iPhone.'


async def device_list():
    devices = []
    for device in await asyncio.wait_for(usbmux.list_devices(), 5):
        if not device.is_usb:
            continue
        name, state = 'iPhone / iPad', 'unauthorized'
        try:
            async with await asyncio.wait_for(create_using_usbmux(serial=device.serial, autopair=False, connection_type='USB'), 3) as lockdown:
                name = lockdown.all_values.get('DeviceName', name)
                state = 'device' if lockdown.paired else 'unauthorized'
        except Exception:
            pass
        devices.append(dict(udid=device.serial, name=name, state=state))
        if len(devices) == 8:
            break
    emit(devices=devices)


async def pair(udid):
    async with await create_using_usbmux(serial=udid, autopair=True, pair_timeout=45, connection_type='USB'):
        emit(kind='status', message='iPhone vinculado. Ya puedes abrir su visor.')


async def view(udid, read_only=True):
    async with contextlib.AsyncExitStack() as stack:
        lockdown = await stack.enter_async_context(await create_using_usbmux(serial=udid, autopair=False, connection_type='USB'))
        if not lockdown.paired:
            emit(kind='error', message='Sin confianza. Pulsa Vincular y acepta Confiar en el iPhone.')
            return
        version = tuple(int(p) for p in lockdown.product_version.split('.')[:2])
        provider = lockdown
        if version >= (17,):
            provider = await stack.enter_async_context(PreferredRsdTunnel(serial=udid, autopair=False))
        if version >= (27,):
            from live_view import live_view
            await live_view(provider, read_only, emit)
            return
        dvt = await stack.enter_async_context(DvtProvider(provider))
        screenshot = await stack.enter_async_context(Screenshot(dvt))
        emit(kind='status', message='iPhone conectado · captura periódica · solo visualización')
        while True:
            raw = await asyncio.wait_for(screenshot.get_screenshot(), 20)
            with Image.open(io.BytesIO(raw)) as image:
                image.thumbnail((1600, 1600))
                output = io.BytesIO()
                image.convert('RGB').save(output, format='JPEG', quality=85)
            emit(kind='frame', data=base64.b64encode(output.getvalue()).decode('ascii'))
            await asyncio.sleep(0.75)


async def main():
    parser = argparse.ArgumentParser()
    parser.add_argument('action', choices=['list', 'watch', 'view', 'pair'])
    parser.add_argument('udid', nargs='?')
    parser.add_argument('--read-only', action='store_true')
    args = parser.parse_args()
    if args.action not in ('list', 'watch'):
        import re
        if not re.fullmatch(r'(?:[0-9a-fA-F]{40}|[0-9a-fA-F]{8}-[0-9a-fA-F]{16})', args.udid or ''):
            parser.error('Invalid UDID')
    try:
        if args.action == 'list':
            await device_list()
        elif args.action == 'watch':
            while True:
                try:
                    await device_list()
                except Exception as exc:
                    emit(devices=[], error=error_message(exc))
                await asyncio.sleep(6)
        elif args.action == 'pair':
            await asyncio.wait_for(pair(args.udid), 50)
        else:
            await view(args.udid, args.read_only)
        return 0
    except Exception as exc:
        traceback.print_exc(file=sys.stderr)
        emit(kind='error', message=error_message(exc))
        return 1


if __name__ == '__main__':
    logging.basicConfig(level=logging.CRITICAL, stream=sys.stderr)
    sys.exit(asyncio.run(main()))
