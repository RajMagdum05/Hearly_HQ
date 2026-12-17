"""Generates short Hindi / Marathi / Hinglish speech clips (mp3) with edge-tts into fixtures/speech_extra/.
Only fixed, non-private test sentences are sent to the TTS service. Convert to WAV with:
  dotnet bin/Release/net10.0-windows/Hearly.Listen.Vad.Tests.dll --convert <in.mp3> <out.wav>
Usage: python make_extra_speech.py <out_dir>"""
import asyncio, os, sys
import edge_tts

out = sys.argv[1]
os.makedirs(out, exist_ok=True)
ITEMS = {
    "hi_1": ("hi-IN-SwaraNeural", "आज हम सीखेंगे कि एरे में स्लाइडिंग विंडो कैसे काम करती है।"),
    "hi_2": ("hi-IN-MadhurNeural", "रिकर्शन का मतलब है कि कोई फ़ंक्शन खुद को तब तक बुलाता है जब तक बेस केस न आ जाए।"),
    "mr_1": ("mr-IN-AarohiNeural", "आज आपण शिकणार आहोत की ॲरेमध्ये स्लाइडिंग विंडो कसे काम करते."),
    "mr_2": ("mr-IN-ManoharNeural", "कृपया शुक्रवार संध्याकाळपूर्वी तुमचा असाइनमेंट सबमिट करायला विसरू नका."),
    "hinglish_1": ("hi-IN-SwaraNeural", "Toh guys, aaj hum dekhenge ki sliding window kaise kaam karti hai, aur time complexity kaise reduce hoti hai."),
    "hinglish_2": ("hi-IN-MadhurNeural", "Yahan loop mein hum naya element add karte hain aur purana element subtract kar dete hain, samajh aaya?"),
}


async def main():
    for name, (voice, text) in ITEMS.items():
        await edge_tts.Communicate(text, voice).save(os.path.join(out, name + ".mp3"))
        print("ok", name)

asyncio.run(main())
