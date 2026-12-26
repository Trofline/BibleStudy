package de.trofline.biblestudy;

import com.google.common.util.concurrent.ListenableFuture;
import com.google.mlkit.genai.common.DownloadCallback;
import com.google.mlkit.genai.common.FeatureStatus;
import com.google.mlkit.genai.common.GenAiException;
import com.google.mlkit.genai.common.StreamingCallback;
import com.google.mlkit.genai.prompt.Candidate;
import com.google.mlkit.genai.prompt.GenerateContentRequest;
import com.google.mlkit.genai.prompt.GenerateContentResponse;
import com.google.mlkit.genai.prompt.Generation;
import com.google.mlkit.genai.prompt.TextPart;
import com.google.mlkit.genai.prompt.java.GenerativeModelFutures;

import java.util.List;
import java.util.concurrent.ConcurrentHashMap;
import java.util.concurrent.ExecutionException;
import java.util.concurrent.TimeUnit;
import java.util.concurrent.atomic.AtomicInteger;

/**
 * Gemini Nano, the AI that some Android phones have built in, asked through Google's ML Kit. There are no C# bindings for the finished
 * version of that library, so this small class uses it and offers the app a few plain functions (Mobile/AndroidDeviceAi.cs). Everything runs on
 * the phone. The app asks again and again how far an answer is; nothing here calls into the app.
 * None of these functions may be called on the main thread: they can wait for the system service.
 */
public final class DeviceAi {
    // how an answer stands; the numbers are known to AndroidDeviceAi.cs
    private static final int RUNNING = 0, DONE = 1, REFUSED = 2, TOO_LONG = 3, BUSY = 5, NOT_READY = 6, QUOTA = 7, FAILED = 9;

    private static final class Job {
        final StringBuffer text = new StringBuffer();
        volatile int stand = RUNNING;
        volatile long loaded;
        volatile ListenableFuture<?> future;
    }

    private static final ConcurrentHashMap<Integer, Job> jobs = new ConcurrentHashMap<>();
    private static final AtomicInteger last = new AtomicInteger();
    private static GenerativeModelFutures model;

    private DeviceAi() { }

    private static synchronized GenerativeModelFutures model() {
        if (model == null) model = GenerativeModelFutures.from(Generation.INSTANCE.getClient());
        return model;
    }

    /** 0 = this phone has none, 1 = can be loaded, 2 = is being loaded, 3 = ready. */
    public static int state() {
        try {
            Integer status = model().checkStatus().get(15, TimeUnit.SECONDS);
            if (status == null) return 0;
            switch (status) {
                case FeatureStatus.DOWNLOADABLE: return 1;
                case FeatureStatus.DOWNLOADING: return 2;
                case FeatureStatus.AVAILABLE: return 3;
                default: return 0;
            }
        } catch (Throwable e) {   // also a phone without the service, or a library class the phone does not know
            android.util.Log.i("BibleStudy", "[ai] state: " + e);
            return 0;
        }
    }

    /** How many tokens the model reads and writes for one question; 0 when it does not tell. */
    public static int context() {
        try {
            Integer limit = model().getTokenLimit().get(15, TimeUnit.SECONDS);
            return limit == null ? 0 : limit;
        } catch (Throwable e) {
            return 0;
        }
    }

    /** Starts loading the model; the number is asked with stand() and loaded(). */
    public static int download() {
        final Job job = new Job();
        final int id = add(job);
        try {
            job.future = model().download(new DownloadCallback() {
                @Override public void onDownloadProgress(long bytes) { job.loaded = bytes; }
                @Override public void onDownloadCompleted() { job.stand = DONE; }
                @Override public void onDownloadFailed(GenAiException e) { fail(job, e); }
            });
            job.future.addListener(() -> finish(job), Runnable::run);
        } catch (Throwable e) {
            fail(job, e);
        }
        return id;
    }

    /** Starts an answer. */
    public static int ask(String prompt, int maxTokens) {
        final Job job = new Job();
        final int id = add(job);
        try {
            GenerateContentRequest.Builder request = new GenerateContentRequest.Builder(new TextPart(prompt));
            request.setMaxOutputTokens(maxTokens);
            request.setCandidateCount(1);
            job.future = model().generateContent(request.build(), new StreamingCallback() {
                @Override public void onNewText(String piece) { if (piece != null) job.text.append(piece); }
            });
            job.future.addListener(() -> finish(job), Runnable::run);
        } catch (Throwable e) {
            fail(job, e);
        }
        return id;
    }

    /** How the job stands. Asked before text(): what is done has its whole text. */
    public static int stand(int id) {
        Job job = jobs.get(id);
        return job == null ? FAILED : job.stand;
    }

    public static String text(int id) {
        Job job = jobs.get(id);
        return job == null ? "" : job.text.toString();
    }

    public static long loaded(int id) {
        Job job = jobs.get(id);
        return job == null ? 0 : job.loaded;
    }

    /** The app needs this job no longer: an answer that still runs is stopped (a download goes on in the system). */
    public static void end(int id, boolean stop) {
        Job job = jobs.remove(id);
        if (stop && job != null && job.future != null) job.future.cancel(true);
    }

    private static int add(Job job) {
        int id = last.incrementAndGet();
        jobs.put(id, job);
        return id;
    }

    /** The call is over: its text is complete, or it tells why there is none. */
    private static void finish(Job job) {
        if (job.stand != RUNNING) return;
        try {
            Object result = job.future.get();
            if (result instanceof GenerateContentResponse) {
                List<Candidate> all = ((GenerateContentResponse) result).getCandidates();
                String whole = all.isEmpty() ? null : all.get(0).getText();
                if (whole != null && whole.length() > job.text.length()) { job.text.setLength(0); job.text.append(whole); }
                // nothing at all, and no error: what Google's safety filter holds back comes like that
                if (job.text.length() == 0) { job.stand = REFUSED; return; }
            }
            job.stand = DONE;
        } catch (ExecutionException e) {
            fail(job, e.getCause() == null ? e : e.getCause());
        } catch (Throwable e) {
            fail(job, e);
        }
    }

    private static void fail(Job job, Throwable e) {
        android.util.Log.i("BibleStudy", "[ai] " + e);
        int stand = FAILED;
        if (e instanceof GenAiException) {
            switch (((GenAiException) e).getErrorCode()) {
                case GenAiException.ErrorCode.REQUEST_TOO_LARGE: stand = TOO_LONG; break;
                case GenAiException.ErrorCode.BUSY: stand = BUSY; break;
                case GenAiException.ErrorCode.BACKGROUND_USE_BLOCKED: stand = BUSY; break;
                case GenAiException.ErrorCode.PER_APP_BATTERY_USE_QUOTA_EXCEEDED: stand = QUOTA; break;
                case GenAiException.ErrorCode.REQUEST_PROCESSING_ERROR:
                case GenAiException.ErrorCode.RESPONSE_PROCESSING_ERROR: stand = REFUSED; break;   // the safety check of the question or the answer
                case GenAiException.ErrorCode.NOT_AVAILABLE:
                case GenAiException.ErrorCode.NEEDS_SYSTEM_UPDATE:
                case GenAiException.ErrorCode.FEATURE_NOT_FOUND:
                case GenAiException.ErrorCode.NOT_ENOUGH_DISK_SPACE: stand = NOT_READY; break;
                default: break;
            }
        }
        job.stand = stand;
    }
}
