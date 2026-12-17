"""Builds 10/15/20/25/30 s test clips per language from fixed, non-private TTS sentences (edge-tts).
Step 1: python make_clips.py gen <work_dir>        -> one mp3 per sentence (sent to the TTS service)
Step 2: convert each mp3 to 16 kHz mono WAV with the Vad test project's --convert mode (see run_all.ps1)
Step 3: python make_clips.py build <work_dir> <out_dir> -> clips/<lang>_<N>s.wav (+ refs.json)
Clips use whole sentences (largest set that fits) and are padded with silence to the exact length."""
import asyncio, json, os, sys, wave
import numpy as np

VOICES = {"en": "en-IN-NeerjaNeural", "hi": "hi-IN-SwaraNeural", "mr": "mr-IN-AarohiNeural", "hg": "hi-IN-SwaraNeural"}
S = {
 "en": ["Today we will learn how a sliding window works in an array problem.",
        "First, we keep two pointers, one at the start and one at the end of the window.",
        "At every step we add the new element on the right and remove the old element on the left.",
        "This way we never recompute the sum from scratch, so the time complexity drops from order n squared to order n.",
        "Let us take an example array with the numbers four, one, three, seven, and two.",
        "For a window of size three, the first sum is eight, and the next sum is eleven.",
        "Remember to update the maximum value after every slide of the window.",
        "That is the whole idea, and you can practise it with the problems in the homework."],
 "hi": ["आज हम सीखेंगे कि ऐरे में स्लाइडिंग विंडो कैसे काम करती है।",
        "सबसे पहले हम दो पॉइंटर रखते हैं, एक विंडो की शुरुआत में और दूसरा उसके अंत में।",
        "हर कदम पर हम दाईं ओर से नया तत्व जोड़ते हैं और बाईं ओर से पुराना तत्व हटा देते हैं।",
        "इस तरह हमें हर बार जोड़ को शुरू से नहीं निकालना पड़ता, इसलिए समय की जटिलता घटकर ऑर्डर एन रह जाती है।",
        "चलिए एक उदाहरण लेते हैं, जिसमें संख्याएँ चार, एक, तीन, सात और दो हैं।",
        "तीन आकार की विंडो के लिए पहला जोड़ आठ है और अगला जोड़ ग्यारह है।",
        "हर बार विंडो खिसकाने के बाद अधिकतम मान को अपडेट करना न भूलें।",
        "यही पूरा विचार है, और आप इसका अभ्यास गृहकार्य के सवालों से कर सकते हैं।"],
 "mr": ["आज आपण शिकणार आहोत की ॲरेमध्ये स्लाइडिंग विंडो कसे काम करते.",
        "सर्वप्रथम आपण दोन पॉइंटर ठेवतो, एक विंडोच्या सुरुवातीला आणि दुसरा शेवटाला.",
        "प्रत्येक पायरीवर आपण उजवीकडून नवीन घटक जोडतो आणि डावीकडून जुना घटक काढून टाकतो.",
        "अशा प्रकारे बेरीज पुन्हा पहिल्यापासून काढावी लागत नाही, म्हणून वेळेची गुंतागुंत कमी होऊन ऑर्डर एन होते.",
        "चला एक उदाहरण घेऊया, ज्यामध्ये संख्या चार, एक, तीन, सात आणि दोन आहेत.",
        "तीन आकाराच्या विंडोसाठी पहिली बेरीज आठ आहे आणि पुढची बेरीज अकरा आहे.",
        "प्रत्येक वेळी विंडो सरकवल्यानंतर कमाल मूल्य अपडेट करायला विसरू नका.",
        "हीच संपूर्ण कल्पना आहे, आणि तुम्ही गृहपाठातील प्रश्नांनी सराव करू शकता."],
 "hg": ["Toh guys, aaj hum dekhenge ki sliding window kaise kaam karti hai.",
        "Sabse pehle hum do pointers rakhte hain, ek window ke start mein aur ek end mein.",
        "Har step par hum right side se naya element add karte hain aur left side se purana element remove kar dete hain.",
        "Is tarah hume sum ko scratch se calculate nahi karna padta, isliye time complexity order n square se order n ho jati hai.",
        "Chalo ek example lete hain, jisme numbers hain four, one, three, seven aur two.",
        "Window size three ke liye pehla sum eight hai aur next sum eleven hai.",
        "Har slide ke baad maximum value update karna mat bhoolna.",
        "Bas yahi poora idea hai, aur aap homework ke problems se isse practise kar sakte ho."],
}
TARGETS = [10, 15, 20, 25, 30]
SR = 16000


async def gen(work):
    import edge_tts
    os.makedirs(work, exist_ok=True)
    for lang, sents in S.items():
        for i, t in enumerate(sents):
            await edge_tts.Communicate(t, VOICES[lang]).save(os.path.join(work, f"{lang}_{i}.mp3"))
            print("ok", lang, i)


def read(path):
    with wave.open(path) as w:
        assert w.getframerate() == SR and w.getnchannels() == 1
        return np.frombuffer(w.readframes(w.getnframes()), dtype=np.int16)


def build(work, out):
    os.makedirs(out, exist_ok=True)
    gap = np.zeros(int(0.3 * SR), dtype=np.int16)
    refs = {}
    for lang, sents in S.items():
        wavs = [read(os.path.join(work, f"{lang}_{i}.wav")) for i in range(len(sents))]
        for target in TARGETS:
            parts, used, total = [], [], 0
            for i in list(range(len(wavs))) * 2:  # cycle the pool, skipping sentences that no longer fit
                w = wavs[i]
                add = len(w) + (len(gap) if parts else 0)
                if total + add > target * SR - SR // 4:
                    continue
                if parts: parts.append(gap)
                parts.append(w); total += add; used.append(i)
            audio = np.concatenate(parts)
            audio = np.concatenate([audio, np.zeros(target * SR - len(audio), dtype=np.int16)])
            name = f"{lang}_{target}s"
            with wave.open(os.path.join(out, name + ".wav"), "wb") as o:
                o.setnchannels(1); o.setsampwidth(2); o.setframerate(SR); o.writeframes(audio.tobytes())
            refs[name] = {"lang": lang, "target_s": target, "speech_s": round(total / SR, 1), "text": " ".join(sents[i] for i in used)}
    json.dump(refs, open(os.path.join(out, "refs.json"), "w", encoding="utf-8"), ensure_ascii=False, indent=1)
    for k, v in refs.items(): print(k, v["speech_s"], "s speech,", len(v["text"].split()), "words")


if __name__ == "__main__":
    if sys.argv[1] == "gen": asyncio.run(gen(sys.argv[2]))
    else: build(sys.argv[2], sys.argv[3])
