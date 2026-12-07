package com.haoyunlai.shotfield;

import android.content.Context;
import android.media.MediaCodec;
import android.media.MediaCodecInfo;
import android.media.MediaFormat;
import android.media.MediaMuxer;
import android.os.Environment;

import java.io.File;
import java.io.IOException;
import java.nio.ByteBuffer;
import java.nio.ByteOrder;
import java.util.ArrayList;
import java.util.List;

/**
 * ShotField in-app MP4 encoder bridge (route 1-B: buffer readback, no NDK).
 *
 * Supports synchronized AVC video + AAC 48kHz stereo audio muxing.
 * Pre-start encoded packets are buffered until all enabled tracks report
 * INFO_OUTPUT_FORMAT_CHANGED and start the MediaMuxer.
 */
public class ShotFieldVideoEncoder {

    private static final long TIMEOUT_US = 10000L;
    private static final int MAX_PENDING_SAMPLES = 512;

    private static final class PendingSample {
        final boolean isVideo;
        final ByteBuffer data;
        final MediaCodec.BufferInfo info;

        PendingSample(boolean isVideo, ByteBuffer src, MediaCodec.BufferInfo srcInfo) {
            this.isVideo = isVideo;
            byte[] copy = new byte[srcInfo.size];
            src.position(srcInfo.offset);
            src.limit(srcInfo.offset + srcInfo.size);
            src.get(copy);
            this.data = ByteBuffer.wrap(copy);
            this.info = new MediaCodec.BufferInfo();
            this.info.set(0, copy.length, srcInfo.presentationTimeUs, srcInfo.flags);
        }
    }

    private final Context context;
    private MediaCodec codec;
    private MediaCodec audioCodec;
    private MediaMuxer muxer;
    private MediaFormat videoFormat;
    private MediaFormat audioFormat;
    private int videoTrackIndex = -1;
    private int audioTrackIndex = -1;
    private boolean audioEnabled;
    private int audioSampleRate = 48000;
    private int audioChannels = 2;
    private boolean muxerStarted;
    private boolean configured;
    private boolean stopped;
    private boolean videoEos;
    private boolean audioEos;

    private final List<PendingSample> pendingSamples = new ArrayList<>();
    private long lastWrittenVideoPtsUs = -1L;
    private long lastWrittenAudioPtsUs = -1L;
    private long lastQueuedAudioPtsUs = -1L;

    private int width;
    private int height;
    private int frameCount;
    private long firstFrameUs = -1L;
    private long lastFrameUs;
    private String outputPath;
    private String error;

    public ShotFieldVideoEncoder(Context context) {
        this.context = context;
    }

    public synchronized void configure(int width, int height, int fps, int bitrate, String fileName)
            throws IOException {
        if (configured) throw new IllegalStateException("encoder already configured");
        this.width = width;
        this.height = height;

        File dir = context.getExternalFilesDir(Environment.DIRECTORY_MOVIES);
        if (dir == null) dir = context.getExternalFilesDir(null);
        if (dir == null) throw new IOException("external files dir unavailable");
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

        muxer = new MediaMuxer(outputPath, MediaMuxer.OutputFormat.MUXER_OUTPUT_MPEG_4);
        configured = true;
    }

    public synchronized void configureAudio(int sampleRate, int channelCount, int bitrate)
            throws IOException {
        if (!configured || stopped) throw new IllegalStateException("video encoder must be configured first");
        if (audioEnabled) throw new IllegalStateException("audio encoder already configured");

        audioSampleRate = Math.max(8000, sampleRate);
        audioChannels = Math.max(1, channelCount);

        MediaFormat format = MediaFormat.createAudioFormat(
                MediaFormat.MIMETYPE_AUDIO_AAC, audioSampleRate, audioChannels);
        format.setInteger(MediaFormat.KEY_AAC_PROFILE,
                MediaCodecInfo.CodecProfileLevel.AACObjectLC);
        format.setInteger(MediaFormat.KEY_BIT_RATE, bitrate > 0 ? bitrate : 128000);
        format.setInteger(MediaFormat.KEY_MAX_INPUT_SIZE, 32768);

        audioCodec = MediaCodec.createEncoderByType(MediaFormat.MIMETYPE_AUDIO_AAC);
        audioCodec.configure(format, null, null, MediaCodec.CONFIGURE_FLAG_ENCODE);
        audioCodec.start();
        audioEnabled = true;
    }

    public synchronized void pushFrame(byte[] rgba, long timestampUs) {
        if (!configured || stopped) throw new IllegalStateException("encoder not ready");
        if (rgba == null || rgba.length != width * height * 4) {
            throw new IllegalArgumentException("rgba size mismatch: expected "
                    + (width * height * 4) + " got " + (rgba == null ? 0 : rgba.length));
        }

        if (firstFrameUs < 0) firstFrameUs = timestampUs;
        lastFrameUs = timestampUs;

        int index = dequeueInputWithDrain(codec);
        if (index < 0) throw new IllegalStateException("encoder input buffer busy");
        ByteBuffer input = codec.getInputBuffer(index);
        input.clear();
        input.order(ByteOrder.LITTLE_ENDIAN);
        byte[] nv12 = convertRgbaToNv12(rgba, width, height);
        input.put(nv12);

        int flags = frameCount == 0 ? MediaCodec.BUFFER_FLAG_KEY_FRAME : 0;
        codec.queueInputBuffer(index, 0, nv12.length, timestampUs - firstFrameUs, flags);
        frameCount++;
        drainAll(false);
    }

    public synchronized void pushAudioPcm16(byte[] pcm16, long timestampUs) {
        if (!configured || stopped || !audioEnabled || audioCodec == null) return;
        if (pcm16 == null || pcm16.length == 0) return;

        int bytesPerFrame = Math.max(2, audioChannels * 2);
        int offset = 0;
        long ptsUs = Math.max(timestampUs, lastQueuedAudioPtsUs + 1L);
        if (lastQueuedAudioPtsUs < 0L) ptsUs = Math.max(0L, timestampUs);

        while (offset < pcm16.length) {
            int index = dequeueInputWithDrain(audioCodec);
            if (index < 0) throw new IllegalStateException("audio encoder input buffer busy");
            ByteBuffer input = audioCodec.getInputBuffer(index);
            input.clear();
            int maxBytes = (input.remaining() / bytesPerFrame) * bytesPerFrame;
            if (maxBytes <= 0) maxBytes = Math.min(pcm16.length - offset, input.remaining());
            int chunk = Math.min(pcm16.length - offset, maxBytes);
            input.put(pcm16, offset, chunk);
            audioCodec.queueInputBuffer(index, 0, chunk, ptsUs, 0);
            lastQueuedAudioPtsUs = ptsUs;
            long framesInChunk = chunk / bytesPerFrame;
            ptsUs += (framesInChunk * 1_000_000L) / audioSampleRate;
            offset += chunk;
            drainAll(false);
        }
    }

    public synchronized void stop() {
        if (!configured || stopped) return;
        stopped = true;
        try {
            queueEos(codec, Math.max(0L, lastFrameUs - Math.max(0L, firstFrameUs)));
            if (audioEnabled && audioCodec != null) {
                queueEos(audioCodec, Math.max(0L, lastQueuedAudioPtsUs + 1000L));
            } else {
                audioEos = true;
            }
            drainBothUntilEos();
            maybeStartMuxer();
            if (muxer != null && muxerStarted) muxer.stop();

            File out = new File(outputPath);
            long bytes = out.exists() ? out.length() : -1L;
            if (frameCount == 0 || bytes <= 0) {
                error = "empty output: frames=" + frameCount + " bytes=" + bytes;
                throw new IllegalStateException(error);
            }
        } finally {
            release();
        }
    }

    public synchronized void release() {
        stopped = true;
        if (codec != null) {
            try { codec.stop(); } catch (Exception ignored) { }
            try { codec.release(); } catch (Exception ignored) { }
            codec = null;
        }
        if (audioCodec != null) {
            try { audioCodec.stop(); } catch (Exception ignored) { }
            try { audioCodec.release(); } catch (Exception ignored) { }
            audioCodec = null;
        }
        if (muxer != null) {
            try { if (muxerStarted) muxer.stop(); } catch (Exception ignored) { }
            try { muxer.release(); } catch (Exception ignored) { }
            muxer = null;
        }
        pendingSamples.clear();
        videoFormat = null;
        audioFormat = null;
        muxerStarted = false;
        audioEnabled = false;
        videoTrackIndex = -1;
        audioTrackIndex = -1;
    }

    public String getOutputPath() { return outputPath; }
    public long getDurationMs() {
        if (firstFrameUs < 0) return 0L;
        return Math.max(0L, (lastFrameUs - firstFrameUs) / 1000L);
    }
    public long getFileSizeBytes() {
        File f = new File(outputPath);
        return f.exists() ? f.length() : 0L;
    }
    public int getWidth() { return width; }
    public int getHeight() { return height; }
    public int getFrameCount() { return frameCount; }
    public String getError() { return error; }

    private int dequeueInputWithDrain(MediaCodec target) {
        for (int attempt = 0; attempt < 8; attempt++) {
            int index = target.dequeueInputBuffer(TIMEOUT_US);
            if (index >= 0) return index;
            drainAll(false);
        }
        return -1;
    }

    private void queueEos(MediaCodec target, long ptsUs) {
        if (target == null) return;
        int eosIndex = dequeueInputWithDrain(target);
        if (eosIndex >= 0) {
            target.queueInputBuffer(eosIndex, 0, 0, ptsUs, MediaCodec.BUFFER_FLAG_END_OF_STREAM);
        }
    }

    private void drainAll(boolean block) {
        drainCodec(codec, true, block);
        if (audioEnabled && audioCodec != null) {
            drainCodec(audioCodec, false, block);
        }
    }

    private void drainBothUntilEos() {
        for (int iter = 0; iter < 500; iter++) {
            if (videoEos && (!audioEnabled || audioEos)) break;
            if (!videoEos) drainCodec(codec, true, true);
            if (audioEnabled && !audioEos) drainCodec(audioCodec, false, true);
        }
    }

    private void drainCodec(MediaCodec target, boolean isVideo, boolean block) {
        if (target == null) return;
        MediaCodec.BufferInfo info = new MediaCodec.BufferInfo();
        while (true) {
            int index = target.dequeueOutputBuffer(info, block ? TIMEOUT_US : 0L);
            if (index == MediaCodec.INFO_TRY_AGAIN_LATER) break;
            if (index == MediaCodec.INFO_OUTPUT_FORMAT_CHANGED) {
                if (isVideo) videoFormat = target.getOutputFormat();
                else audioFormat = target.getOutputFormat();
                maybeStartMuxer();
                continue;
            }
            if (index < 0) continue;

            ByteBuffer out = target.getOutputBuffer(index);
            boolean isConfig = (info.flags & MediaCodec.BUFFER_FLAG_CODEC_CONFIG) != 0;
            if (!isConfig && out != null && info.size > 0) {
                if (muxerStarted) {
                    out.position(info.offset);
                    out.limit(info.offset + info.size);
                    writeSampleToMuxer(isVideo, out, info);
                } else if (pendingSamples.size() < MAX_PENDING_SAMPLES) {
                    pendingSamples.add(new PendingSample(isVideo, out, info));
                }
            }
            target.releaseOutputBuffer(index, false);

            if ((info.flags & MediaCodec.BUFFER_FLAG_END_OF_STREAM) != 0) {
                if (isVideo) videoEos = true;
                else audioEos = true;
                break;
            }
            if (!block) break;
        }
    }

    private void maybeStartMuxer() {
        if (muxerStarted || muxer == null || videoFormat == null) return;
        if (audioEnabled && audioFormat == null) return;

        videoTrackIndex = muxer.addTrack(videoFormat);
        if (audioEnabled) {
            audioTrackIndex = muxer.addTrack(audioFormat);
        }
        muxer.start();
        muxerStarted = true;

        for (int i = 0; i < pendingSamples.size(); i++) {
            PendingSample sample = pendingSamples.get(i);
            writeSampleToMuxer(sample.isVideo, sample.data, sample.info);
        }
        pendingSamples.clear();
    }

    private void writeSampleToMuxer(boolean isVideo, ByteBuffer data, MediaCodec.BufferInfo info) {
        int track = isVideo ? videoTrackIndex : audioTrackIndex;
        if (track < 0) return;
        if (isVideo) {
            if (info.presentationTimeUs <= lastWrittenVideoPtsUs) {
                info.presentationTimeUs = lastWrittenVideoPtsUs + 1L;
            }
            lastWrittenVideoPtsUs = info.presentationTimeUs;
        } else {
            if (info.presentationTimeUs <= lastWrittenAudioPtsUs) {
                info.presentationTimeUs = lastWrittenAudioPtsUs + 1L;
            }
            lastWrittenAudioPtsUs = info.presentationTimeUs;
        }
        muxer.writeSampleData(track, data, info);
    }

    private static byte[] convertRgbaToNv12(byte[] rgba, int w, int h) {
        int ySize = w * h;
        byte[] nv12 = new byte[ySize + ySize / 2];
        for (int j = 0; j < h; j++) {
            for (int i = 0; i < w; i++) {
                int p = (j * w + i) * 4;
                int r = rgba[p] & 0xff;
                int g = rgba[p + 1] & 0xff;
                int b = rgba[p + 2] & 0xff;
                int y = (int) (16 + (65.738 * r + 129.057 * g + 25.064 * b) / 256.0);
                nv12[j * w + i] = (byte) clamp(y);
                if ((i & 1) == 0 && (j & 1) == 0) {
                    int u = (int) (128 + (-37.949 * r - 74.203 * g + 112.772 * b) / 256.0);
                    int v = (int) (128 + (112.772 * r - 93.786 * g - 18.214 * b) / 256.0);
                    int q = ySize + ((j >> 1) * (w >> 1) + (i >> 1)) * 2;
                    nv12[q] = (byte) clamp(u);
                    nv12[q + 1] = (byte) clamp(v);
                }
            }
        }
        return nv12;
    }

    private static int clamp(int v) {
        return v < 0 ? 0 : (v > 255 ? 255 : v);
    }
}
