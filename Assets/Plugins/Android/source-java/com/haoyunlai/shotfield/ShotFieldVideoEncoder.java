package com.haoyunlai.shotfield;

import android.content.Context;
import android.media.MediaCodec;
import android.media.MediaCodecInfo;
import android.media.MediaFormat;
import android.media.MediaExtractor;
import android.media.MediaMuxer;
import android.os.Environment;
import android.os.SystemClock;
import android.util.Log;

import java.io.File;
import java.io.IOException;
import java.nio.ByteBuffer;

/**
 * ShotField in-app MP4 encoder bridge (route 1-B: buffer readback, no NDK).
 *
 * AVC is finalized independently of optional AAC. Called from Unity C#
 * through AndroidJavaObject; every method is expected on the Unity thread.
 *
 * Input frames are RGBA8888 bytes; the encoder converts them to NV12
 * (COLOR_FormatYUV420SemiPlanar) before queueing them to MediaCodec.
 */
public class ShotFieldVideoEncoder {

    private static final long TIMEOUT_US = 10000L;
    private static final long MAX_STALL_MS = 5000L;

    private final Context context;
    private MediaCodec codec;
    private MediaMuxer muxer;
    private int trackIndex = -1;
    private int audioSampleRate;
    private int audioChannels;
    private int audioBitrate;
    private byte[] pendingAudioPcm;
    private boolean muxerStarted;
    private boolean configured;
    private boolean stopped;

    private int width;
    private int height;
    private int frameCount;
    private int writtenFrames;
    private int frameRate;
    private byte[] nv12;
    private long firstFrameUs = -1L;
    private long lastFrameUs;
    private String outputPath;
    private File silentFile;
    private String error;

    public ShotFieldVideoEncoder(Context context) {
        this.context = context;
    }

    /**
     * Configure codec and muxer, create the app-specific Movies directory.
     *
     * @param width   frame width in pixels
     * @param height  frame height in pixels
     * @param fps     target frame rate
     * @param bitrate AVC bit rate in bits per second
     * @param fileName output mp4 file name (directory resolved on device)
     */
    public synchronized void configure(int width, int height, int fps, int bitrate, String fileName)
            throws IOException {
        if (configured) throw new IllegalStateException("encoder already configured");
        if (width <= 0 || height <= 0 || (width & 1) != 0 || (height & 1) != 0 || fps <= 0)
            throw new IllegalArgumentException("AVC requires positive even dimensions and a positive frame rate");
        this.width = width;
        this.height = height;
        frameRate = fps;
        nv12 = new byte[width * height * 3 / 2];

        File dir = context.getExternalFilesDir(Environment.DIRECTORY_MOVIES);
        if (dir == null) dir = context.getExternalFilesDir(null);
        if (dir == null) throw new IOException("external files dir unavailable");
        // fileName may carry a relative subdirectory (e.g. Build/Video/xxx.mp4);
        // create every missing parent directory.
        File outputFile = new File(dir, fileName);
        File parent = outputFile.getParentFile();
        if (parent != null && !parent.exists() && !parent.mkdirs()) {
            throw new IOException("cannot create dir: " + parent.getAbsolutePath());
        }
        outputPath = outputFile.getAbsolutePath();

        MediaFormat format = MediaFormat.createVideoFormat(
                MediaFormat.MIMETYPE_VIDEO_AVC, width, height);
        format.setInteger(MediaFormat.KEY_COLOR_FORMAT,
                MediaCodecInfo.CodecCapabilities.COLOR_FormatYUV420SemiPlanar);
        format.setInteger(MediaFormat.KEY_BIT_RATE, bitrate);
        format.setInteger(MediaFormat.KEY_FRAME_RATE, fps);
        format.setInteger(MediaFormat.KEY_I_FRAME_INTERVAL, 1);

        codec = MediaCodec.createEncoderByType(MediaFormat.MIMETYPE_VIDEO_AVC);
        codec.configure(format, null, null, MediaCodec.CONFIGURE_FLAG_ENCODE);
        codec.start();

        silentFile = createStagingFile("video");
        muxer = new MediaMuxer(silentFile.getAbsolutePath(), MediaMuxer.OutputFormat.MUXER_OUTPUT_MPEG_4);
        configured = true;
    }

    public synchronized void configureAudio(int sampleRate, int channels, int bitrate) {
        if (!configured || stopped || sampleRate <= 0 || channels < 1 || channels > 2 || bitrate <= 0) return;
        audioSampleRate = sampleRate;
        audioChannels = channels;
        audioBitrate = bitrate;
    }

    public synchronized void pushAudioPcm(byte[] pcm16) {
        if (!configured || stopped || audioChannels == 0 || pcm16 == null
                || pcm16.length == 0 || pcm16.length % (audioChannels * 2) != 0) return;
        pendingAudioPcm = pcm16;
    }

    /**
     * Feed one RGBA8888 frame. Timestamps are in microseconds and do not need
     * to start at zero; the first frame is remapped to zero by the encoder.
     */
    public synchronized void pushFrame(byte[] rgba, long timestampUs) {
        if (!configured || stopped) throw new IllegalStateException("encoder not ready");
        if (rgba == null || rgba.length != width * height * 4) {
            throw new IllegalArgumentException("rgba size mismatch: expected "
                    + (width * height * 4) + " got " + (rgba == null ? 0 : rgba.length));
        }

        if (firstFrameUs < 0) firstFrameUs = timestampUs;
        lastFrameUs = timestampUs;

        int index = acquireVideoInput();
        ByteBuffer input = codec.getInputBuffer(index);
        input.clear();
        convertRgbaToNv12(rgba, width, height, nv12);
        input.put(nv12);

        int flags = frameCount == 0 ? MediaCodec.BUFFER_FLAG_KEY_FRAME : 0;
        codec.queueInputBuffer(index, 0, nv12.length,
                timestampUs - firstFrameUs, flags);
        frameCount++;
        drain(false);
    }

    /**
     * Signal end of stream, flush remaining encoded samples, finalize the mp4.
     * Throws IllegalStateException when the output is empty (0 frames or
     * 0 bytes) so the caller never ships a silent broken file.
     */
    public synchronized void stop() {
        if (!configured || stopped) return;
        stopped = true;
        try {
            if (frameCount == 0) throw new IllegalStateException("no video frames submitted");
            int eosIndex = acquireVideoInput();
            codec.queueInputBuffer(eosIndex, 0, 0,
                    lastFrameUs - firstFrameUs + 1_000_000L / frameRate, MediaCodec.BUFFER_FLAG_END_OF_STREAM);
            drain(true);
            if (writtenFrames != frameCount || !muxerStarted)
                throw new IllegalStateException("incomplete AVC: submitted=" + frameCount + " written=" + writtenFrames);
            muxerStarted = false;
            muxer.stop();
            muxer.release();
            muxer = null;
            releaseVideoCodec();
            publish();
        } catch (Exception ex) {
            error = ex.getMessage();
            throw new IllegalStateException("MP4 finalization failed", ex);
        } finally {
            release();
        }
    }

    public synchronized void release() {
        stopped = true;
        releaseVideoCodec();
        pendingAudioPcm = null;
        nv12 = null;
        if (muxer != null) {
            try { if (muxerStarted) muxer.stop(); } catch (Exception ignored) { }
            try { muxer.release(); } catch (Exception ignored) { }
            muxer = null;
        }
        muxerStarted = false;
        trackIndex = -1;
    }

    private void releaseVideoCodec() {
        if (codec == null) return;
        try { codec.stop(); } catch (Exception ignored) { }
        try { codec.release(); } catch (Exception ignored) { }
        codec = null;
    }

    public String getOutputPath() { return outputPath; }
    public long getDurationMs() {
        if (firstFrameUs < 0) return 0L;
        return (lastFrameUs - firstFrameUs + 1_000_000L / frameRate) / 1000L;
    }
    public long getFileSizeBytes() {
        File f = new File(outputPath);
        return f.exists() ? f.length() : 0L;
    }
    public int getWidth() { return width; }
    public int getHeight() { return height; }
    public int getFrameCount() { return writtenFrames; }
    public String getError() { return error; }

    private int acquireVideoInput() {
        long deadline = SystemClock.elapsedRealtime() + MAX_STALL_MS;
        do {
            int index = codec.dequeueInputBuffer(TIMEOUT_US);
            if (index >= 0) return index;
            drain(false);
        } while (SystemClock.elapsedRealtime() < deadline);
        throw new IllegalStateException("AVC input timed out");
    }

    private void drain(boolean untilEos) {
        MediaCodec.BufferInfo info = new MediaCodec.BufferInfo();
        long deadline = SystemClock.elapsedRealtime() + MAX_STALL_MS;
        while (true) {
            int index = codec.dequeueOutputBuffer(info, untilEos ? TIMEOUT_US : 0L);
            if (index == MediaCodec.INFO_TRY_AGAIN_LATER) {
                if (!untilEos) return;
                if (SystemClock.elapsedRealtime() >= deadline)
                    throw new IllegalStateException("AVC end of stream timed out");
                continue;
            }
            if (index == MediaCodec.INFO_OUTPUT_FORMAT_CHANGED) {
                if (trackIndex < 0) {
                    trackIndex = muxer.addTrack(codec.getOutputFormat());
                    muxer.start();
                    muxerStarted = true;
                }
                continue;
            }
            if (index < 0) continue;

            ByteBuffer out = codec.getOutputBuffer(index);
            if (muxerStarted && out != null && info.size > 0
                    && (info.flags & MediaCodec.BUFFER_FLAG_CODEC_CONFIG) == 0) {
                out.position(info.offset);
                out.limit(info.offset + info.size);
                muxer.writeSampleData(trackIndex, out, info);
                writtenFrames++;
            }
            deadline = SystemClock.elapsedRealtime() + MAX_STALL_MS;
            codec.releaseOutputBuffer(index, false);

            if ((info.flags & MediaCodec.BUFFER_FLAG_END_OF_STREAM) != 0) break;
        }
    }

    private File createStagingFile(String track) throws IOException {
        File staging = new File(new File(outputPath).getParentFile(), ".staging");
        if (!staging.isDirectory() && !staging.mkdirs()) throw new IOException("cannot create staging directory");
        return File.createTempFile("shotfield-" + track + "-", ".mp4", staging);
    }

    private void publish() throws IOException {
        File target = new File(outputPath);
        if (target.exists()) throw new IOException("export name already exists");
        if (pendingAudioPcm != null) {
            try {
                File combined = createStagingFile("combined");
                muxAudio(combined);
                if (combined.length() > 0 && combined.renameTo(target)) {
                    Log.i("ShotFieldMP4", "[MP4] audio=AAC");
                    return;
                }
                Log.w("ShotFieldMP4", "[MP4] audio=fallback reason=publish");
            } catch (Exception ex) {
                Log.w("ShotFieldMP4", "[MP4] audio=fallback reason=" + ex.getClass().getSimpleName(), ex);
            }
        }
        if (silentFile.length() <= 0 || !silentFile.renameTo(target))
            throw new IOException("could not publish video-only MP4");
        Log.i("ShotFieldMP4", "[MP4] audio=none");
    }

    private void muxAudio(File combined) throws IOException {
        MediaExtractor extractor = new MediaExtractor();
        MediaCodec audio = null;
        MediaMuxer output = null;
        try {
            extractor.setDataSource(silentFile.getAbsolutePath());
            MediaFormat videoFormat = extractor.getTrackFormat(0);
            extractor.selectTrack(0);
            MediaFormat format = MediaFormat.createAudioFormat(MediaFormat.MIMETYPE_AUDIO_AAC, audioSampleRate, audioChannels);
            format.setInteger(MediaFormat.KEY_AAC_PROFILE, MediaCodecInfo.CodecProfileLevel.AACObjectLC);
            format.setInteger(MediaFormat.KEY_BIT_RATE, audioBitrate);
            audio = MediaCodec.createEncoderByType(MediaFormat.MIMETYPE_AUDIO_AAC);
            audio.configure(format, null, null, MediaCodec.CONFIGURE_FLAG_ENCODE);
            audio.start();
            output = new MediaMuxer(combined.getAbsolutePath(), MediaMuxer.OutputFormat.MUXER_OUTPUT_MPEG_4);
            int videoTrack = output.addTrack(videoFormat);
            encodeAndWriteAudio(audio, output);
            copyVideo(extractor, output, videoTrack);
            output.stop();
        } finally {
            try {
                if (output != null) output.release();
            } finally {
                try {
                    if (audio != null) audio.release();
                } finally {
                    extractor.release();
                }
            }
        }
    }

    private void encodeAndWriteAudio(MediaCodec audio, MediaMuxer output) throws IOException {
        int bytesPerSample = audioChannels * 2;
        int offset = 0;
        int track = -1;
        int samples = 0;
        boolean eosQueued = false;
        MediaCodec.BufferInfo info = new MediaCodec.BufferInfo();
        long deadline = SystemClock.elapsedRealtime() + MAX_STALL_MS;
        while (SystemClock.elapsedRealtime() < deadline) {
            if (!eosQueued) {
                int index = audio.dequeueInputBuffer(TIMEOUT_US);
                if (index >= 0) {
                    ByteBuffer input = audio.getInputBuffer(index);
                    input.clear();
                    int chunk = Math.min(input.remaining(), pendingAudioPcm.length - offset);
                    chunk -= chunk % bytesPerSample;
                    eosQueued = offset == pendingAudioPcm.length;
                    if (!eosQueued && chunk == 0) throw new IOException("AAC input buffer too small");
                    input.put(pendingAudioPcm, offset, chunk);
                    long ptsUs = (offset / bytesPerSample) * 1_000_000L / audioSampleRate;
                    audio.queueInputBuffer(index, 0, chunk, ptsUs,
                            eosQueued ? MediaCodec.BUFFER_FLAG_END_OF_STREAM : 0);
                    offset += chunk;
                    deadline = SystemClock.elapsedRealtime() + MAX_STALL_MS;
                }
            }

            int index = audio.dequeueOutputBuffer(info, TIMEOUT_US);
            if (index == MediaCodec.INFO_OUTPUT_FORMAT_CHANGED) {
                track = output.addTrack(audio.getOutputFormat());
                output.start();
                continue;
            }
            if (index < 0) continue;
            if (track >= 0 && info.size > 0 && (info.flags & MediaCodec.BUFFER_FLAG_CODEC_CONFIG) == 0) {
                ByteBuffer buffer = audio.getOutputBuffer(index);
                buffer.position(info.offset);
                buffer.limit(info.offset + info.size);
                output.writeSampleData(track, buffer, info);
                samples++;
            }
            audio.releaseOutputBuffer(index, false);
            if ((info.flags & MediaCodec.BUFFER_FLAG_END_OF_STREAM) != 0) {
                if (samples == 0) throw new IOException("AAC produced no samples");
                return;
            }
            deadline = SystemClock.elapsedRealtime() + MAX_STALL_MS;
        }
        throw new IOException("AAC encoder timed out");
    }

    private void copyVideo(MediaExtractor extractor, MediaMuxer output, int videoTrack) throws IOException {
        ByteBuffer buffer = ByteBuffer.allocateDirect(64 * 1024);
        MediaCodec.BufferInfo info = new MediaCodec.BufferInfo();
        int count = 0;
        while (extractor.getSampleTime() >= 0) {
            int required = Math.toIntExact(extractor.getSampleSize());
            if (required > buffer.capacity()) buffer = ByteBuffer.allocateDirect(required);
            buffer.clear();
            int size = extractor.readSampleData(buffer, 0);
            if (size <= 0) throw new IOException("missing AVC sample during remux");
            buffer.position(0);
            buffer.limit(size);
            int flags = (extractor.getSampleFlags() & MediaExtractor.SAMPLE_FLAG_SYNC) != 0
                    ? MediaCodec.BUFFER_FLAG_KEY_FRAME : 0;
            info.set(0, size, extractor.getSampleTime(), flags);
            output.writeSampleData(videoTrack, buffer, info);
            count++;
            extractor.advance();
        }
        if (count != writtenFrames) throw new IOException("lost AVC samples during remux");
    }
    private static void convertRgbaToNv12(byte[] rgba, int w, int h, byte[] nv12) {
        int ySize = w * h;
        for (int j = 0; j < h; j++) {
            int rowBase = j * w;
            boolean evenRow = (j & 1) == 0;
            int uvRowBase = ySize + (j >> 1) * w;
            for (int i = 0; i < w; i++) {
                int p = (rowBase + i) * 4;
                int r = rgba[p] & 0xff;
                int g = rgba[p + 1] & 0xff;
                int b = rgba[p + 2] & 0xff;
                int y = 16 + ((66 * r + 129 * g + 25 * b + 128) >> 8);
                nv12[rowBase + i] = (byte) clamp(y);
                if (evenRow && (i & 1) == 0) {
                    int u = 128 + ((-38 * r - 74 * g + 112 * b + 128) >> 8);
                    int v = 128 + ((112 * r - 94 * g - 18 * b + 128) >> 8);
                    int q = uvRowBase + i;
                    nv12[q] = (byte) clamp(u);
                    nv12[q + 1] = (byte) clamp(v);
                }
            }
        }
    }

    private static int clamp(int v) {
        return v < 0 ? 0 : (v > 255 ? 255 : v);
    }
}
