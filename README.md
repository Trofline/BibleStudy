# Data for the search in your own words

BibleStudy downloads `meaning-1.bsm` from this branch once, in the background. Please do not delete the branch: without it that search cannot be set up on new devices.

The file holds a cut-down copy of [paraphrase-multilingual-MiniLM-L12-v2](https://huggingface.co/sentence-transformers/paraphrase-multilingual-MiniLM-L12-v2) (Apache-2.0, weights reduced to one byte, vocabulary shortened) and numbers computed from public domain Bible translations. It is made by `tools/MeaningSearch/build_pack.py` on the main branch.

SHA-256: `7e4b8a0c36dae7c841d1047ba4834dd242932305320c9ffac9bdc81d99ae0de8`
