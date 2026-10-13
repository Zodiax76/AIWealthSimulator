# RAG evaluation: retrieval

Run 2026-10-13 14:04 on this PC. Dataset `rag-v1` (54 questions: 14 dev, 40 test; 10 unanswerable). 
Corpus: `KnowledgeBase/`, 11 files, 62 chunks, embedded with `nomic-embed-text` in 8.7 s. k = 4.

## Retrieval ranking (answerable test questions, no evidence floor)

| Mode | Hit@4 | Recall@4 | Precision@4 | MRR | nDCG@4 | Median time |
|---|---|---|---|---|---|---|
| Vector only | 91 % | 91 % | 23 % | 0.909 | 0.909 | 43 ms |
| BM25 only | 91 % | 91 % | 23 % | 0.790 | 0.821 | 3 ms |
| Hybrid (RRF) | 100 % | 100 % | 25 % | 0.899 | 0.925 | 47 ms |
| Hybrid + MMR | 100 % | 100 % | 25 % | 0.894 | 0.921 | 43 ms |

Hit@k: a relevant passage is among the k returned. Recall@k: share of the relevant passages returned. Precision@k: share of the k returned that are relevant (most questions have one relevant passage, so its ceiling is about 25%). MRR: 1 / rank of the first relevant passage. nDCG@k: rank-weighted, 1 = ideal.

## Evidence floor (cosine similarity)

Chosen on the dev split only, as the middle of the best plateau of balanced accuracy, then applied to the test split.

| Floor | Dev: answerable kept | Dev: unanswerable rejected | Balanced |
|---|---|---|---|
| 0.400 | 82 % | 0 % | 41 % |
| 0.425 | 82 % | 0 % | 41 % |
| 0.450 | 82 % | 0 % | 41 % |
| 0.475 | 82 % | 0 % | 41 % |
| 0.500 | 82 % | 0 % | 41 % |
| 0.525 | 82 % | 33 % | 58 % |
| 0.550 | 82 % | 33 % | 58 % |
| 0.575 | 82 % | 33 % | 58 % |
| 0.600 | 82 % | 33 % | 58 % |
| 0.625 | 82 % | 100 % | 91 % |
| 0.650 ← | 82 % | 100 % | 91 % |
| 0.675 | 73 % | 100 % | 86 % |
| 0.700 | 64 % | 100 % | 82 % |
| 0.725 | 45 % | 100 % | 73 % |
| 0.750 | 27 % | 100 % | 64 % |
| 0.775 | 9 % | 100 % | 55 % |
| 0.800 | 0 % | 100 % | 50 % |

**On the test split at 0.650:** answerable questions kept a relevant passage 91 %; unanswerable questions were left with no evidence 86 % (balanced 88 %). 
The app's configured floor (0.55) on the test split: 100 % / 0 %.

