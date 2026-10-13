// ollama-render renders tool-calling conversations into the exact prompt text Ollama gives the model, using
// Ollama's own template package at the version LocalAI\runtime runs (go.mod pins it). The fine-tuning dataset is
// built from this text, so the model trains on the layout it is served with (see
// docs/finetune/FINDING-TOOL-TEMPLATE-MISMATCH.md).
//
//	ollama-render <template file> < conversations.jsonl > rendered.jsonl
//
// Each input line is {"messages": [...], "tools": [...]}, parsed the way Ollama parses a /api/chat request body.
// Each output line is {"text": ..., "prompts": [...]}:
//   - text: the whole conversation, ending with the final answer and <|im_end|>, for training;
//   - prompts: for every assistant turn, the prompt Ollama renders when the conversation so far is sent to /api/chat
//     (it ends "<|im_start|>assistant\n"). The tool checks that each one is a prefix of text, so the training text
//     and what the model sees at serving time cannot drift apart.
package main

import (
	"bufio"
	"bytes"
	"encoding/json"
	"fmt"
	"os"
	"strings"

	"github.com/ollama/ollama/api"
	"github.com/ollama/ollama/template"
)

type conversation struct {
	Messages []api.Message `json:"messages"`
	Tools    []api.Tool    `json:"tools"`
}

type rendered struct {
	Text    string   `json:"text"`
	Prompts []string `json:"prompts"`
}

func render(t *template.Template, msgs []api.Message, tools []api.Tool) (string, error) {
	// server/prompt.go renderPrompt, with no thinking (the app never sets think).
	var b bytes.Buffer
	if err := t.Execute(&b, template.Values{Messages: msgs, Tools: tools}); err != nil {
		return "", err
	}
	return b.String(), nil
}

func main() {
	if len(os.Args) != 2 {
		fmt.Fprintln(os.Stderr, "usage: ollama-render <template file> < conversations.jsonl > rendered.jsonl")
		os.Exit(2)
	}
	src, err := os.ReadFile(os.Args[1])
	if err != nil {
		fmt.Fprintln(os.Stderr, err)
		os.Exit(1)
	}
	t, err := template.Parse(string(src))
	if err != nil {
		fmt.Fprintln(os.Stderr, "template:", err)
		os.Exit(1)
	}

	in := bufio.NewScanner(os.Stdin)
	in.Buffer(make([]byte, 0, 1<<20), 64<<20)
	out := bufio.NewWriter(os.Stdout)
	defer out.Flush()
	enc := json.NewEncoder(out)
	enc.SetEscapeHTML(false)

	for n := 1; in.Scan(); n++ {
		line := bytes.TrimSpace(in.Bytes())
		if len(line) == 0 {
			continue
		}
		var c conversation
		if err := json.Unmarshal(line, &c); err != nil {
			fmt.Fprintf(os.Stderr, "line %d: %v\n", n, err)
			os.Exit(1)
		}
		last := len(c.Messages) - 1
		if last < 0 || c.Messages[last].Role != "assistant" {
			fmt.Fprintf(os.Stderr, "line %d: a conversation must end with the assistant's answer\n", n)
			os.Exit(1)
		}
		full, err := render(t, c.Messages, c.Tools)
		if err != nil {
			fmt.Fprintf(os.Stderr, "line %d: %v\n", n, err)
			os.Exit(1)
		}
		// The template leaves the final assistant turn open (it is where generation continues); the model must
		// learn to close it, so training text ends with the stop token Ollama's Qwen2.5 parameters use.
		r := rendered{Text: full + "<|im_end|>"}
		for i, m := range c.Messages {
			if m.Role != "assistant" {
				continue
			}
			p, err := render(t, c.Messages[:i], c.Tools)
			if err != nil {
				fmt.Fprintf(os.Stderr, "line %d: %v\n", n, err)
				os.Exit(1)
			}
			if !strings.HasPrefix(r.Text, p) {
				fmt.Fprintf(os.Stderr, "line %d: the prompt for assistant turn %d is not a prefix of the conversation\n", n, i)
				os.Exit(1)
			}
			r.Prompts = append(r.Prompts, p)
		}
		if err := enc.Encode(r); err != nil {
			fmt.Fprintln(os.Stderr, err)
			os.Exit(1)
		}
	}
	if err := in.Err(); err != nil {
		fmt.Fprintln(os.Stderr, err)
		os.Exit(1)
	}
}
