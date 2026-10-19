"""The narrated walkthrough of AIWealth Advisor's fine-tuned local AI: the tutor before and after fine-tuning, live in the
learning assistant, and why the copilot stays on the 7B (tools/record_local_ai_video.py records it).

Each scene runs against the app on its built-in demo data with one AI configuration ("config"):
- "before": LocalAi:TutorModel "", the previous behaviour: the main model, aiwealth-advisor:7b, answered the learning
  assistant too;
- "after": LocalAi:TutorModel aiwealth-tutor:3b-ft3, the current setting (appsettings.json, commit 3991010).
The recorder starts the app once per configuration, because the setting is read at start-up.

Each beat is (narration, action, argument), as in tools/demo_script.py. Extra actions here: learn (mode, question) asks
the learning assistant; copilot (question) asks the Ask AI drawer; slide (name) shows one of the SLIDES below. The
model's thinking time is cut from the picture, and a note on screen says how long the reply really took.

Every figure is one measured and recorded in the repository:
- docs/ai-eval/tutor-qwen2.5-3b.md, tutor-aiwealth-tutor-3b-ft.md, -ft2.md, -ft3.md: the 140 held-out conversations;
- docs/ai-eval/tutor-aiwealth-advisor-7b.socratic.md: the 7B on the 22 Socratic items;
- docs/decisions/ADR-014 and docs/finetune/TUTOR-RESULTS.md: dataset, split and training settings;
- ..\\AIWealthSimulator-env\\ai-platform\\runs\\qlora-tutor-3b-20261014-0929\\run.json: the ft3 training run;
- docs/ai-eval/aiwealth-advisor-3b-2026-10-12.md (44/84), aiwealth-advisor-3b-ft2.md (50/84),
  aiwealth-advisor-7b-2026-10-14-0228.md (57/84): the 84 copilot questions;
- docs/finetune/TRACE-EMPTY-COMPARISONS.md and LocalAI/finetune/gate/: the comparison gate (ft4 92.5%, ft5 83.3% on the
  finetune branch).
"""

CLIENT = "ClientLogin"
ADMIN = "AdminLogin"
PRIYA = ("demo@aiwealth.local", "Demo@1234", CLIENT)
OPS = ("admin@aiwealth.local", "Admin@123", ADMIN)

ASK = "What is an exit load, and does the simulator charge one?"
TUTOR = "Is an exit load charged every year?"
COMPARE = "Compare the Flexi Cap fund and the Bluechip Index fund."

# Words the voice says better spelt another way. Captions keep the written form.
SAY = {
    "Qwen2.5-3B": "Kwen 2.5, 3 B", "Qwen": "Kwen", "QLoRA": "Q-LoRA", "LoRA": "LoRA", "GGUF": "G G U F",
    "3b-ft3": "3 B, F T 3", "ft3": "F T 3", "ft4": "F T 4", "ft5": "F T 5", "ft2": "F T 2",
    "7B": "7 B", "3B": "3 B", "T4": "T 4", "11535": "1 1 5 3 5", "aiwealth-advisor": "AI Wealth advisor",
    "aiwealth-tutor": "AI Wealth tutor", "AIWealth": "AI Wealth", "TutorModel": "Tutor Model", "84": "84",
}

T = "section[aria-labelledby='tutorTitle'] "    # the fine-tuned tutor table on /AiLab/Evaluations

SCENES = [
    {"id": "la-00-intro", "title": "The local AI in AI Wealth Simulator", "config": "after", "as": PRIYA, "start": "/Learn", "beats": [
        ("AI Wealth Simulator has its own private AI, AIWealth Advisor. It runs on this PC, on the project's own Ollama, "
         "so nothing leaves the machine.", "move", (900, 420)),
        ("It has two jobs. The copilot, in the Ask AI drawer, answers portfolio questions by calling the simulator's "
         "twelve tools.", "hover", ".topbar [data-ask-ai]"),
        ("The learning assistant explains ideas from the knowledge base with checked citations, quizzes you, or tutors "
         "you. This is the job we fine-tuned.", "hover", ".learn-modes"),
    ]},
    {"id": "la-01-before", "title": "Before: the main model answered everything", "config": "before", "warm": "aiwealth-advisor:7b", "as": PRIYA, "start": "/Learn", "beats": [
        ("First, the previous setting. TutorModel is empty, so the learning assistant falls back to the main model, the "
         "7B advisor.", "move", (760, 560)),
        ("A cited answer, and the last line names the model: aiwealth-advisor 7B.", "learn", ("ask", ASK)),
        ("", "hover", "#learnTitle"),
        ("Now Tutor me. A tutor should reply with a guiding question, not the answer.", "learn", ("socratic", TUTOR)),
        ("The 7B says the answer, not annually, before it asks. On the 22 held-out Socratic test items it passed 50.0 "
         "percent.", "hover", ".copilot-log .msg.ai:last-child .body"),
    ]},
    {"id": "la-02-training", "title": "How the tutor was fine-tuned", "config": "after", "as": OPS, "start": "slide:pipeline", "beats": [
        ("The dataset came from the app itself: its own prompts over its 62 knowledge-base chunks, keeping a target only "
         "if the app's own checks passed it.", "hover", "#step-data"),
        ("Six tasks, split by document: 924 training, 74 validation and 140 test conversations, from documents never "
         "trained on.", "hover", "#step-split"),
        ("Then QLoRA of Qwen2.5-3B Instruct on a free Kaggle T4, because this PC's GT 710 can't train.", "hover", "#step-train"),
        ("Exported as a GGUF file, it is served by the app's own Ollama as aiwealth-tutor 3b-ft3.", "hover", "#step-serve"),
        ("The AI Laboratory keeps the real ft3 run: 1,084 training conversations, two epochs, 136 steps, and the losses "
         "the trainer logged.", "goto", "/AiLab/Run/qlora-tutor-3b-20261014-0929"),
        ("", "hover", "canvas"),
    ]},
    {"id": "la-03-results", "title": "Measured: before and after", "config": "after", "as": OPS, "start": "/AiLab/Evaluations", "beats": [
        ("Every model was scored on the same 140 held-out conversations, by the app's own checks.", "scrollto", "#tutorTitle"),
        ("The untouched Qwen 3B base passed 50.7 percent. The first fine-tune passed 87.1, but Socratic tutoring fell "
         "from 72.7 to 50.0.", "hover", T + "tr:has(td:text-is('socratic'))"),
        ("ft3 retrained with open Socratic questions: 90.7 percent overall, with Socratic back to 72.7.", "hover", T + "tr:has(td:text-is('All tasks'))"),
        ("Against the base, abstention went from 60.5 to 100 percent, quizzes from 57.6 to 93.9, and risk explanations "
         "from 0 to 100.", "hover", T + "tr:has(td:text-is('abstain'))"),
        ("Its limits: it abstains on 4 of 22 answerable questions, and gives the answer away in 6 of 22 Socratic turns.",
         "hover", T + "tr:has(td:text-is('qa'))"),
    ]},
    {"id": "la-04-after", "title": "After: the fine-tuned tutor, live", "config": "after", "warm": "aiwealth-tutor:3b-ft3", "as": PRIYA, "start": "/Learn", "beats": [
        ("Now the current setting, TutorModel aiwealth-tutor 3b-ft3, and the same question.", "move", (760, 560)),
        ("A cited answer again, this time written by aiwealth-tutor 3b-ft3.", "learn", ("ask", ASK)),
        ("", "hover", "#learnTitle"),
        ("And the same Tutor me turn.", "learn", ("socratic", TUTOR)),
        ("This time it is only a guiding question, with no answer in it.", "hover", ".copilot-log .msg.ai:last-child .body"),
    ]},
    {"id": "la-05-models", "title": "Which model does which job", "config": "after", "as": OPS, "start": "/AiLab/Models", "beats": [
        ("The Models page shows each model's role: ft3 is the tutor, and the copilot is still aiwealth-advisor 7B.",
         "hover", "tr:has-text('aiwealth-tutor:3b-ft3')"),
        ("", "hover", "tr:has-text('aiwealth-advisor:7b')"),
    ]},
    {"id": "la-06-advisor", "title": "The copilot stays on the 7B", "config": "after", "warm": "aiwealth-advisor:7b", "as": PRIYA, "start": "slide:advisor", "beats": [
        ("We fine-tuned a 3B copilot five times. On the 84 copilot questions, the best passed 50, the stock 3B 44, and "
         "the 7B 57.", "hover", "#adv-84"),
        ("The last two were held to a gate of 95 percent readable fund comparisons. They reached 92.5 and 83.3 percent.",
         "hover", "#adv-gate"),
        ("The small model sometimes wraps the comparison's arguments in a list. Ollama can't read that as a tool call, "
         "so the app gets an empty reply.", "hover", "#adv-why"),
        ("So the copilot stays on the 7B, which compares funds reliably.", "goto", "/Client/Dashboard"),
        ("", "copilot", COMPARE),
        ("Its figures come from the compare funds tool, and none is flagged by the app's check.", "hover", "#copilotLog .msg:last-child .tool-call"),
        ("In short: the fine-tuned 3B tutor passes 90.7 percent, against 50.7 for its base. The copilot stays on the 7B. "
         "Both run privately on this PC.", "wait", None),
    ]},
]

SLIDES = {
    "pipeline": {
        "title": "How the tutor was fine-tuned",
        "steps": [
            ("step-data", "1 · Dataset from the app", [
                "The app's own prompts over the 62 knowledge-base chunks",
                "A target kept only if the app's checks pass it: GroundedAnswers.Validate, CheckQuizAnswer, CheckSocratic",
                "Six tasks: cited answers, abstention, Bloom quizzes, Socratic turns, structured concepts, risk explanations"]),
            ("step-split", "2 · Split by document", [
                "tutor-ds-v1: train 924 · valid 74 · test 140",
                "Test documents never trained on: goal-planning, accounts-and-kyc",
                "ft3 trained on tutor-ds-v3: v1 + 160 open Socratic turns (1,084 train)"]),
            ("step-train", "3 · QLoRA on a free cloud GPU", [
                "Qwen2.5-3B-Instruct, 4-bit base, LoRA r 16 on attention and MLP",
                "Unsloth on a Kaggle Tesla T4, 2 epochs",
                "This PC's GeForce GT 710 can't run CUDA training"]),
            ("step-serve", "4 · Served on this PC", [
                "Q4_K_M GGUF imported as aiwealth-tutor:3b-ft3",
                "AIWealth Advisor's own Ollama, port 11535",
                "Selected by LocalAi:TutorModel"]),
        ],
        "foot": "Sources: docs/decisions/ADR-014, docs/finetune/TUTOR-RESULTS.md, ai-platform/runs/qlora-tutor-3b-20261014-0929/run.json",
    },
    "advisor": {
        "title": "The fine-tuned 3B copilot: tried five times, not used",
        "steps": [
            ("adv-84", "84 copilot questions (all checks)", [
                "aiwealth-advisor:7b: 57/84",
                "Best fine-tuned 3B on all 84 (ft2): 50/84",
                "Stock 3B: 44/84 (52.4%)"]),
            ("adv-gate", "Comparison gate: 120 calls, at least 95% readable", [
                "ft3: 35.0%  (fail)",
                "ft4: 92.5%  (fail)",
                "ft5: 83.3%  (fail)"]),
            ("adv-why", "Why it fails", [
                "It sometimes wraps compare_funds arguments in a list",
                "Ollama's parser needs an object, so it drops the call",
                "The app receives an empty reply"]),
            ("adv-keep", "Decision", [
                "The copilot stays on aiwealth-advisor:7b",
                "The tutor, aiwealth-tutor:3b-ft3, is in use"]),
        ],
        "foot": "Sources: docs/ai-eval/aiwealth-advisor-7b-2026-10-14-0228.md, -3b-ft2.md, -3b-2026-10-12.md; "
                "docs/finetune/TRACE-EMPTY-COMPARISONS.md; LocalAI/finetune/gate/",
    },
}
