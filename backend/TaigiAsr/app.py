"""在 LTC 後端同一台主機執行 Breeze-ASR-26 台語辨識。"""

from contextlib import asynccontextmanager
from io import BytesIO
import os
from threading import Lock
import wave

from fastapi import FastAPI, HTTPException, Request
from faster_whisper import WhisperModel
import numpy as np
from starlette.concurrency import run_in_threadpool


MAX_AUDIO_BYTES = 1024 * 1024
MODEL_ID = "paulpengtw/faster-whisper-Breeze-ASR-26"
inference_lock = Lock()


@asynccontextmanager
async def lifespan(app: FastAPI):
    device = os.getenv("TAIGI_ASR_DEVICE", "cpu")
    compute_type = os.getenv("TAIGI_ASR_COMPUTE_TYPE", "int8")
    app.state.model = WhisperModel(os.getenv("TAIGI_ASR_MODEL", MODEL_ID), device=device, compute_type=compute_type)
    yield


app = FastAPI(lifespan=lifespan)


def transcribe(model: WhisperModel, wav: bytearray) -> str:
    # Unity 固定傳送單聲道、16 kHz、16 位元的 PCM WAV。
    with wave.open(BytesIO(wav), "rb") as clip:
        if (clip.getnchannels(), clip.getframerate(), clip.getsampwidth()) != (1, 16000, 2):
            raise ValueError("Expected 16 kHz mono PCM16")
        pcm = clip.readframes(clip.getnframes())
        if not pcm or len(pcm) != clip.getnframes() * 2:
            raise ValueError("Invalid PCM data")
    audio = np.frombuffer(pcm, dtype="<i2").astype(np.float32) / 32768

    # 模型以 zh 語言標記解碼台語音訊。VAD 用來濾除安靜片段。
    segments, _ = model.transcribe(
        audio, language="zh", task="transcribe", beam_size=1,
        vad_filter=True, condition_on_previous_text=False,
    )
    return "".join(segment.text for segment in segments).strip()


@app.post("/transcribe")
async def transcribe_wav(request: Request):
    if request.headers.get("content-type", "").lower() != "audio/wav":
        raise HTTPException(415, "Expected audio/wav")

    wav = bytearray()
    async for chunk in request.stream():
        if len(wav) + len(chunk) > MAX_AUDIO_BYTES:
            raise HTTPException(413, "Recording is too large")
        wav.extend(chunk)
    if len(wav) <= 44 or wav[:4] != b"RIFF" or wav[8:12] != b"WAVE":
        raise HTTPException(400, "Invalid WAV")

    if not inference_lock.acquire(blocking=False):
        raise HTTPException(429, "Transcriber is busy")
    try:
        transcript = await run_in_threadpool(transcribe, request.app.state.model, wav)
    except (wave.Error, EOFError, ValueError):
        raise HTTPException(400, "Cannot decode WAV") from None
    finally:
        inference_lock.release()
    return {"transcript": transcript}
