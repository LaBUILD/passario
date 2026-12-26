"""Ponte entre o Passarinho/PassarIO e a biblioteca ShazamIO.

Modos:
  recognize.py <arquivo.wav>   reconhece um arquivo e imprime uma resposta JSON (stdout)
  recognize.py --check         confere a instalação
  recognize.py --serve         fica aberto: lê um caminho de WAV por linha (stdin) e responde
                               uma linha JSON por pedido: {"ok": true, "result": {...}}
                               ou {"ok": false, "error": "Tipo: mensagem"}. A primeira linha é {"ready": true}.

Mensagens da biblioteca vão para o stderr; o stdout só carrega JSON.
"""
import asyncio
import contextlib
import json
import sys
from pathlib import Path

REQUIRED_VERSION = "0.9.0"
TIMEOUT = 20


def _emit(stream, payload):
    stream.write(json.dumps(payload, ensure_ascii=True) + "\n")
    stream.flush()


async def recognize(path):
    from shazamio import Shazam
    async with Shazam() as shazam:
        return await asyncio.wait_for(shazam.recognize(Path(path)), timeout=TIMEOUT)


async def serve(out):
    from shazamio import Shazam
    loop = asyncio.get_running_loop()
    async with Shazam() as shazam:
        _emit(out, {"ready": True})
        while True:
            line = await loop.run_in_executor(None, sys.stdin.readline)
            if not line:
                break  # o programa fechou: termina junto
            path = line.strip()
            if not path:
                continue
            try:
                result = await asyncio.wait_for(shazam.recognize(Path(path)), timeout=TIMEOUT)
                if not isinstance(result, dict):
                    raise ValueError("Unexpected recognition response")
                _emit(out, {"ok": True, "result": result})
            except Exception as exc:  # um pedido com erro não derruba o processo
                _emit(out, {"ok": False, "error": f"{type(exc).__name__}: {exc}"})


def main():
    out = sys.stdout
    try:
        with contextlib.redirect_stdout(sys.stderr):
            if sys.argv[1:] == ["--check"]:
                from shazamio import Shazam  # noqa: F401
                from importlib.metadata import version
                if version("shazamio") != REQUIRED_VERSION:
                    raise RuntimeError(f"Expected ShazamIO {REQUIRED_VERSION}; reinstall dependencies")
                response = {"ready": True}
            elif sys.argv[1:] == ["--serve"]:
                asyncio.run(serve(out))
                return 0
            elif len(sys.argv) == 2:
                response = asyncio.run(recognize(sys.argv[1]))
                if not isinstance(response, dict):
                    raise ValueError("Unexpected recognition response")
            else:
                raise ValueError("Expected WAV path, --check or --serve")
        _emit(out, response)
        return 0
    except Exception as exc:
        print(f"{type(exc).__name__}: {exc}", file=sys.stderr)
        return 1


if __name__ == "__main__":
    sys.exit(main())
